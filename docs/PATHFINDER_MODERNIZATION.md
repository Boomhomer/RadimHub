# Modernizace Pathfinderu

Po vydání RH-071 má přednost modernizace Pathfinderu, po ní Scribe. Výchozí `main` je `a8f1531` s Pathfinderem 1.16.1 a Shellem 0.11.0. Modernizace je vydána 15. 12. 2026 jako Pathfinder 1.17.0 a Controls 0.5.0 (PF-RELEASE).

## PF-RELEASE – schválené zadání · 15. 12. 2026

- Vydat modernizaci z `feature/pathfinder-modernization` (`533cac2`, po rollbacku PNG experimentu se zachováním SVG artworků) jako Pathfinder 1.17.0 a Controls 0.5.0. Ostatní verze beze změny. Aktualizovat changelogy, roadmapu a stav předání. Zachovat dokumentaci SET-01 až SET-12 a RH-080.
- Fast-forward pull schválen. Commit, push pracovní větve a merge do `main` bez přepisu historie, pokud se nezjistí blokátor.
- Cílené ověření sestavení a vizuální kontrola po rollbacku PNG. Nejvýše 10 minut aktivního běhu testů mimo sestavení, malé izolované profily, bez plošné regrese a benchmarků.
- Kompletní Release win-x64 v `artifacts/current` včetně XmlWorkeru. Bez nových funkcí, Scribe a modernizace Nastavení.

## PF-D – schválené zadání · 14. 12. 2026

Navazuje na PF-C (`650b8c3`) na `feature/pathfinder-modernization`. Cílem je dokončit modernizaci a připravit kandidáta k vydání.

- Zohlednit Radimovy osobní poznatky. Žádné nebyly předány, proto jsou vedeny jako nezdokumentované.
- Prověřit synchronní `CanAttemptOpen` při otevírání síťových odkazů a blokující I/O přesunout mimo UI vlákno stávajícími mechanismy. Rozhodovací logika zůstává, dialogy běží na UI vlákně a historie se zapíše až po úspěšném předání ke spuštění. Bez dvojího spuštění, se zahozením zastaralých výsledků a bez neomezených čekajících operací. Odezvu ověřit simulovaným pomalým cílem. Limit zablokovaných kontrol z PF-C je přijatelný.
- Opravit jen doložené vady. Vysvětlit rozdíl 236/255 souborů publikace.
- Radim výslovně schválil nejvýše 10 minut aktivního cíleného ověřování mimo build pro celé PF-D a výjimku z plošné regrese před vydáním. Výsledky PF-A až PF-C se přebírají pro nezměněný kód. Sestavit konzumenty Controls. Fyzické tažení myší vyzkouší Radim, pokud ho nelze bezpečně ověřit.
- Kompletní Release win-x64 v `artifacts/current` včetně XmlWorkeru, s kontrolou běžících procesů bez ukončení uživatelova procesu. Základní spuštění a čisté ukončení publikovaného EXE s izolovanými daty stávajícím testovacím mechanismem, nikdy se skutečným profilem.
- Dokumentovat omezení návratu ke starším verzím. Navrhnout verze a changelogy bez jejich změny: Pathfinder 1.16.1 → 1.17.0, Controls 0.4.0 → 0.5.0, ostatní beze změny.
- Commit a push jen na pracovní větev. Bez merge, tagu, změny verzí a vydání. Mimo rozsah: RH-068, hromadná náhrada cest, implementace RH-080 a Scribe.

## PF-C – schválené zadání · 14. 12. 2026

Navazuje na PF-B (`ab13a30`) na `feature/pathfinder-modernization`.

- RH-021: neblokující kontrola dostupnosti lokálních a UNC cílů mimo UI vlákno. Rozšířit existující mechanismus. Rozlišit dostupné, neexistující, nedostupné (síť, oprávnění, timeout) a neověřené cíle. URL a příkazy se neověřují. Paměťová cache s omezenou platností, omezená souběžnost, žádná neomezená fronta. Překreslení nespouští nový dotaz, ruční obnova je v UI, přednost mají zobrazené položky. Zastaralé výsledky nepřepíší aktuální stav. Timeout nesmí množit blokující operace a ukončení nečeká na síť. Stav se zobrazuje nenápadně ve stávajících kartách. Kontrola nemění data ani nebrání spuštění.
- RH-053: sdílený katalog a renderer FileTypeIcons ve stávající sdílené knihovně, integrace jen v Pathfinderu. Motiv dokumentu se symbolem, zkratkou a barvou, čitelnost nezávisí jen na barvě. Výběr podle přípony bez ohledu na velikost písmen, složené přípony mají přednost. Priorita: ručně zvolená ikona > ikona formátu > obecný soubor. Bez čtení obsahu souborů a registru. Sada 28 formátů dle roadmapy, RHA jen rezerva. Všechny režimy, oba motivy, DPI, omezená cache, zachovaný výkon a schéma 4.
- Dokumentace: zapsat schválený požadavek na samostatně posuvné sidebary (RH-080) do designového standardu a roadmapy, bez implementace.
- Zachovat PF-A, PF-B, tray, aktivaci, schéma 4, ochranu zápisu, přenos a Backup V2. Bez RH-068, Scribe a hromadné náhrady cest. Nejvýše 10 minut aktivního cíleného ověřování mimo build, bez plošné regrese, malé izolované profily, bez skutečných dat a bez potřeby síťového serveru. Kompletní Release win-x64 s XmlWorkerem. Commit a push jen na pracovní větev, bez změny verzí, merge, tagu a vydání. PF-D a Scribe nezahajovat.

## PF-B – schválené zadání · 14. 12. 2026

Radim schválil RH-019 a RH-022 na domácím počítači, návazně na PF-A na `feature/pathfinder-modernization`. Pro osobní katalog běžných skupin a odkazů jde o ruční Drag & Drop pořadí položek uvnitř skupiny a skupin v navigaci, Ctrl/Shift výběr a hromadný přesun, změnu oblíbených a odstranění odkazů po jednom potvrzení. Ruční přesun se nepoužije při hledání, automatickém řazení a v historii; oblíbené zůstávají pohledem na původní položky. Pořadí, identity a stav položek musí přežít restart, export/import a Backup V2 ve schématu 4. Hromadné změny mají jediný bezpečný zápis s návratem při selhání. Skutečné soubory a složky se nemažou.

Nutné je zachovat stávající ochrany LinkStore, kompatibilitu starších dat, Shell, tray, globální aktivaci, motivy a PF-A. Užitečné rozšíření v tomto bloku je zřetelný počet vybraných položek a zrušení výběru v existující liště. Hromadná náhrada cesty, přesun Drag & Drop mezi skupinami, automatizace, RH-068, PF-C, PF-D a Scribe jsou mimo rozsah.

Akceptace je použitelná funkce v aplikaci a kompletní Release win-x64 v `artifacts/current` včetně XmlWorkeru. Schváleno nejvýše 10 minut aktivního cíleného ověřování mimo sestavení na malých izolovaných profilech: pořadí, výběr, hromadné akce, uložení a chyba zápisu, přenos, malý průchod V2, dotčené části PF-A, tray a vizuální kontrola obou motivů při běžné a menší velikosti. Bez plošné regrese. Commit a push pouze na pracovní větev, bez změny verzí, merge, tagu a vydání.

## PF-A – schválené zadání

- RH-001 přidá ke kopírování a do nabídky otevření umístění souboru s označením nebo přímé otevření složky. Lokální a UNC cesty, bez interpretace příkazové řádky a bez čekání UI na síť.
- RH-002 nahradí Vše pohledem Oblíbené. Přepínatelná hvězda, skupiny, globální hledání, stabilní identity, uložení a přenos ve schématu 4.
- RH-020 přidá Naposledy otevřené pro nejvýše 20 úspěšných spuštění bez duplicit. Vymazání historie zachová odkazy. Použít stávající ochrany zápisu, export, import a Backup V2.
- Zachovat původní navigaci, vlastní vykreslování, motivy, tray a aktivaci. Akceptace vyžaduje funkční celek v Release win-x64 s XmlWorkerem v `artifacts/current`. Radim schválil malé izolované scénáře včetně Exploreru, uložení, V2, Shellu a vizuální kontroly obou motivů, běžného a menšího okna do 10 minut aktivního ověřování mimo build. Bez plošné regrese.
- Větev, commity a push pouze na `feature/pathfinder-modernization`. Bez změn verzí, merge, tagu a vydání. PF-B (RH-019, RH-022), PF-C (RH-021, RH-053), PF-D (dokončení a vydání), migrace RH-068 a Scribe nejsou součástí PF-A.

## Závěrečný report PF-A · 14. 12. 2026

**GO pro předání PF-A na pracovní větvi.** Modernizace dosud nebyla vydána. Před zahájením se lokální a vzdálený main shodovaly na `a8f1531`. Zkontrolován výstup RH-071 i skutečné verze projektů. Cizí nesledovaná data zůstala stranou.

### Ovládání a uložení

- RH-001. Úplná cesta dostává vedle kopírování tlačítko složky a příkaz v nabídce karty. Typ cíle ověřuje na pracovním vlákně existující `ShellLocations`. Soubor označí nativní API Exploreru, složka se otevře přímo. Cesta není příkazový řádek. Chyba se zobrazí v aktivním pohledu. URL, názvy příkazů, relativní a neúplné cíle nemají tlačítko umístění.
- RH-002. Výchozí Oblíbené používají dosavadní globální rozložení. Hledání zde zahrnuje i neoblíbené položky ze všech skupin, vyčištění dotazu vrátí oblíbené. Skupiny hledají lokálně. Hvězda i nabídka přepínají stav na původní položce, bez kopií. Čtečka má k dispozici název akce a zaškrtnutí.
- RH-020. Po úspěšném předání ke spuštění seřadí historie až 20 položek podle posledního použití a odstraní duplicity podle ID. Nesleduje dokončení spuštěného programu. Přejmenování přenese stav, smazání odstraní i záznam. V historii je místo řazení tlačítko Vymazat historii. Rozložení sdílí s Oblíbenými.
- `links.json` zůstává ve schématu 4. Volitelné údaje položky `favorite` a `recentRank` mají při absenci hodnoty false a 0 a ve výchozím stavu se vynechávají. Pořadí 1–20 může po smazání obsahovat mezery. Neplatné či duplicitní pořadí se odmítá. Při kolizi pořadí při sloučení se zachová stabilní pořadí shodných pozic a výsledek se omezí na 20. Použit stávající LinkStore, kontrola revize, koordinace s obnovou a publikace z dočasného souboru. Při selhání se změna v paměti vrací zpět.
- Existující přenosový model a Backup V2 zahrnují obě pole, náhled, nahrazení i sloučení. Starší platná data a zálohy načte nová verze bez migrace. Opačný směr není zaručen. Původní model uchovává rozšiřující data, starší striktní čtečka přenosu může nová pole odmítnout. V repozitáři není další samostatný projekt Pathfinderu. Samostatný režim Form1 sdílí model, starší externí EXE nebylo ověřeno.

### Nově provedené ověření

Cíleně v limitu 10 minut mimo sestavení, izolované dočasné profily. Celkem 14 různých testů prošlo v konečných bězích. Žádné dřívější funkční výsledky se nezapočítávají.

- PF-A v Shellu na 22 syntetických položkách ve dvou skupinách. Globální hledání, hvězdy, odebrání bez smazání, spuštění přes testovací delegát, odmítnutý cíl i výjimka spuštění, limit, přesun na začátek, úprava a odstranění v modelu, vymazání, nové načtení. Selektivní publikace a ověření V2, nahrazení změněných dat, řízený restart a otevření nového Shellu s obnovenými pohledy. Skrytí a aktivace zprávou globální zkratky, viditelná tray ikona.
- Tři testy karet (kliknutí včetně sousedních akcí, přístupnost, nabídka klávesnicí), neúplné odkazy a integrovaná správa skupin. Vizuálně tmavé prázdné Oblíbené a dlaždice při 1280 × 820, světlý kompaktní pohled a historie v seznamu při 980 × 720, dialog skupin. Snímky lokálně v `artifacts/pfa`.
- Čtyři testy přenosu bez nových polí (schéma 4, nahrazení a sloučení, neznámá rozšíření, poškození a chyba publikace). Čtyři testy úložiště (schéma 4, budoucí schéma, poškozený soubor, zámek jiného procesu).
- Mimo automatickou sadu ověřeno přes systémový Explorer a jeho seznam oken skutečné označení místního souboru i otevření konkrétní složky s mezerami, diakritikou a znakem &. Test UNC kontroluje přesný předaný řetězec a volbu akce bez připojení. Ověřena chyba chybějícího souboru.
- Jeden meziběh rychlé série spuštění selhal na odepření přístupu při zápisu historie. Příčina přechodného odepření nebyla určena. Po doplnění zpracování událostí UI mezi akcemi a kontroly každého zápisu prošel scénář dvakrát. Navíc při záměrně zablokovaném nahrazení souboru prošla kontrola návratu historie i hvězdy a bajtové shody původního souboru. Při blokaci může uživatel přijít o poslední změnu, aplikace zobrazí chybu.
- Neověřena živá síť, externí starý hostitel, fyzický stisk systémové zkratky, další DPI ani plošná regrese. Rozsah odpovídá změnám v modulu a přenosu. Sdílený Shell, tray a Controls se neměnily.

### Předání PF-A

RH-001, RH-002 a RH-020 dokončeny společně na `feature/pathfinder-modernization`. Po kontrole procesů připraven kompletní Release win-x64 v `artifacts/current` (255 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`). Na jiném počítači je nutné sestavení zopakovat. Ověřeny nezměněné verze Pathfinder 1.16.1, Shell 0.11.0, Core 0.6.0, Integration 2.1.0 a Backup 2.0.0. Nové funkce Pathfinderu patří k budoucímu zvýšení MINOR v PF-D. Bez vydání, tagu a merge. V PF-A nezbývá rozpracovaná funkce. Vyčkat na pokyn k PF-B.

## Závěrečný report PF-B · 14. 12. 2026

**GO pro předání PF-B na pracovní větvi.** Bez vydání. Na domácím počítači se před zahájením lokální větev shodovala s origin na `0a79f01`, pull nebyl potřeba. Pracovní strom obsahoval rozpracované, necommitované PF-B od Codexu z téhož dne. Na tuto práci Claude navázal, zkontroloval ji a opravil. Lokální změna `tests/RadimHub.ImageBatch.Tests/packages.lock.json` je vedlejší efekt restore, nesouvisí s PF-B a zůstala necommitovaná a nedotčená.

### Ovládání a uložení

- RH-019. Řazení má novou volbu **Ruční pořadí** v nabídce řazení i v Nastavení. Pořadí položek i skupin je pořadí v `links.json`, nové pole ani změna schématu 4 nejsou potřeba. Navigace skupin už dřív sledovala pořadí v souboru, jiné ruční řazení v aplikaci nebylo. V ručním režimu lze položku ve skupině přetáhnout na jinou položku stejné skupiny. Indikátor cíle je čára v barvě akcentu: při více kartách v řádku svislá vlevo či vpravo, v jednom sloupci vodorovná nad či pod kartou. Skupinu lze přetáhnout v navigaci nad nebo pod jinou skupinu, Oblíbené a Naposledy otevřené zůstávají pevně nahoře. Přetahování je vypnuté při hledání, automatickém řazení, v Oblíbených a v historii. Historie se dál řadí podle posledního použití, Oblíbené jsou pohledem na původní položky bez vlastního pořadí. Tah z karty nespustí položku a běžné kliknutí otevírá jako dosud.
- RH-022. Ctrl+klik přepíná výběr, Shift+klik vybírá rozsah ve viditelném pořadí (Ctrl+Shift přidává). Vybrané karty mají zvýraznění výběru, tlačítko **Vybrat** v liště ukazuje „Vybráno: N“ a nabízí přesun do skupiny, přidání a odebrání oblíbených, odstranění z Pathfinderu a zrušení výběru. Bez výběru nabízí výběr všech položek pohledu. Během aktivního výběru běžné kliknutí také přepíná výběr a nic nespouští. Výběr ruší Escape (před skrytím do tray), změna skupiny, hledání nebo řazení. Položky, které pohled přestane zobrazovat, se z výběru odstraní.
- Každá hromadná akce i každé přesunutí je jeden zápis stávajícím `LinkStore` s kontrolou revize. Při selhání se změna v paměti vrátí, zobrazí se dosavadní chybové hlášení a soubor zůstává beze změny. Odstranění vyžaduje jedno potvrzení s počtem položek a odstraní jen odkazy. Soubory a složky na disku se nemažou. Spolu s položkou zmizí i její záznam historie. Přesun zachovává ID, oblíbené i historii.
- Přenos a Backup V2 již dříve přenášely pořadí seznamů a řazení. Nahrazení obnoví přesné pořadí. Sloučení zachová místní pořadí existujících položek a nové připojí na konec. Hodnota řazení `manual` je nová: starší sestavení soubor nebo zálohu s ručním řazením nepřijme, jejich stávající ochrany ji ale nepřepíší. Po volbě jiného řazení kompatibilita platí jako po PF-A.
- Opravy rozpracované verze: otevírání karty z klávesnice zůstává zachováno, dialog Nastavení už tiše nepřepíná ruční řazení na Název A–Z, skupinu lze přesunout i na poslední místo, kotva Shift výběru je ID položky a potvrzení odstranění skloňuje počet.

### Nově provedené ověření

Cíleně, izolované dočasné profily, celkem asi 1,5 minuty běhu testů a krátká kontrola snímků, v limitu 10 minut. Výsledky PF-A se přebírají jen pro nezměněné části.

- Nový test `--pathfinder-pfb` v kompozici Shellu na 6 syntetických položkách ve třech skupinách prošel: aktivace z tray zprávou globální zkratky; uložené pořadí v ručním režimu; přesun na začátek a na konec; restart souboru se stejnými ID; pořadí skupin v souboru i navigaci; odmítnutí přesunu mezi skupinami; zákaz při hledání, automatickém řazení, v historii a Oblíbených; přesný návrat ručního pořadí; zachování ručního řazení v Nastavení; běžné kliknutí otevře a zapíše historii; zahájení tahu položku nespustí. Dále Ctrl/Shift výběr, počet v tlačítku, přepínání během výběru, zrušení Escape, filtrem a změnou skupiny; hromadné oblíbené; zablokovaný soubor při hromadném přesunu a přesunutí položky (bajtově shodný soubor, návrat v paměti, výběr zachován); přesun s ID, oblíbenými a historií; odmítnuté a potvrzené odstranění s počtem, skutečný soubor zůstal, historie konzistentní; export a import přes přenosový model do jinak seřazených dat; publikace V2, změna pořadí, ověření, obnova nahrazením, řízený restart, nový Shell zobrazil obnovené ruční pořadí.
- Při ladění testu selhaly dva běhy na chybě testu (očekávané oblíbené). Kód se kvůli nim neměnil.
- Dotčené konzumenty změněných `Form1` a `ItemCard` ověřila stávající skupina `--rozcestnik-theme`: 11 testů prošlo, včetně PF-A a tří testů karet (kliknutí, přístupnost, klávesnice).
- Vizuálně (snímky lokálně v `artifacts/pfb`): tmavé dlaždice 1280 × 820 se 3 vybranými a svislým indikátorem cíle, světlý seznam 980 × 720 s výběrem, tmavý kompaktní seznam 980 × 720 s výběrem, světlé dlaždice 1280 × 820 po obnově V2. Text i lišta se vejdou, výběr je zřetelný v obou motivech.
- Jednorázové odepření zápisu z PF-A se v šesti bězích nevyskytlo.
- Neověřeno: fyzické tažení myší (smyčka OLE Drag & Drop). Ověřena logika přesunu, vykreslení indikátoru a potlačení otevření po zahájení tahu. Publikovaný EXE nebyl spuštěn: bez testovacího hooku by použil skutečný profil a dostupný hook spouští jen celou sadu scénářů obnovy. Shell, tray a integrace se nezměnily. Neověřeno dále DPI mimo 100 %, starší sestavení a plošná regrese.

### Předání PF-B

RH-019 a RH-022 jsou dokončeny na `feature/pathfinder-modernization` (implementace `6831178`), společně s PF-A. Kompletní Release win-x64 je v `artifacts/current` z commitu `6831178`: 236 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`, publikace bez chyb a varování, před výměnou neběžel žádný proces RadimHubu. Počet souborů se liší od 255 v PF-A na jiném počítači, rozdíl nebyl zkoumán. ProductVersion: Shell 0.11.0, Pathfinder 1.16.1, Core 0.6.0, Integration 2.1.0, Backup 2.0.0, XmlWorker 0.4.0, vše `+6831178`. Verze se nemění, nové funkce Pathfinderu patří k plánovanému zvýšení MINOR v PF-D. Na jiném počítači je nutné sestavení zopakovat. Doporučený další krok: Radim si vyzkouší skutečné tažení myší v `artifacts/current`, potom pokyn k PF-C. Bez merge, tagu a vydání. PF-C, PF-D, RH-068 ani Scribe nebyly zahájeny.

## Závěrečný report PF-C · 14. 12. 2026

**GO pro předání PF-C na pracovní větvi.** Bez vydání. Před zahájením se lokální i vzdálená větev shodovaly na `ab13a30`. Pracovní strom obsahoval jen cizí změnu `tests/RadimHub.ImageBatch.Tests/packages.lock.json`, ta zůstala necommitovaná a nedotčená. Implementace je v commitu `e7edeb8`.

### RH-021 – dostupnost cest

- Výchozí stav: sdílený `ShellLocations.Check` už rozlišoval chybějící a nedostupný cíl. `FolderMetadataProvider` řešil metadata složek mimo UI vlákno s cache a omezenou souběžností. Obojí zůstalo beze změny. Nový `PathAvailabilityProvider` sondu `ShellLocations.Check` volá a vzor poskytovatele přebírá.
- Stavy: Dostupné, Chybí (kořen disku nebo sdílení je dosažitelný a cíl tam není), Nedostupné (síť, nepřipojený disk, oprávnění, chyba I/O nebo timeout) a Neověřeno. Neověřují se URL, názvy příkazů, relativní ani neúplné cíle (stejné pravidlo jako u otevření umístění z PF-A).
- Limity: cache v paměti 2 minuty, nejvýše 512 záznamů. Současně běží nejvýše 3 kontroly a ve frontě může čekat nejvýše 256, další zůstanou neověřené do příštího zobrazení. Timeout je 4 s a hlásí stav Nedostupné. Zablokovaná operace označí svůj kořen (disk nebo `\\server\sdílení`) a další cíle na něm se do jejího konce hlásí jako nedostupné bez nového I/O. Zablokované operace mohou být nejvýše 4. Po dosažení limitu se nové kontroly odkládají jako neověřené, i lokální.
- UI: kontrolu spouští jen vytvoření karty, tedy viditelná oblast v pořadí vykreslování. Opakované překreslení a přepnutí pohledu používají stav karty a cache. **F5** nebo „Znovu ověřit dostupnost (F5)“ v nabídce položky zahodí cache a ověří znovu, nejdřív zobrazené karty. Výsledek po obnově, úpravě cesty, odstranění položky nebo zavření modulu se zahodí. Ukončení modulu kontroly jen zruší a nečeká na ně.
- Zobrazení: dlaždice a seznam ukazují před cestou „Chybí ·“ (barva chyby) nebo „Nedostupné ·“ (tlumená barva). Kompaktní seznam ukazuje odznak za názvem stejně jako u neúplného odkazu. Vysvětlení je v tooltipu i v přístupném názvu. Dostupné a neověřené cíle zůstávají beze změny. Neúplný odkaz má přednost. Uložené odkazy se nemění a spuštění se neblokuje. Dosavadní kontrola před spuštěním (`CanAttemptOpen` na UI vlákně) zůstala beze změny.

### RH-053 – ikony formátů

- `FileTypeIcons` v `RadimHub.Controls` (nový soubor, žádná závislost na Pathfinderu) obsahuje katalog 28 formátů z roadmapy, aliasy JPEG a HTM a vektorový renderer. Ikona je stránka dokumentu s barevným pruhem se zkratkou a symbolem rodiny formátu (tabulka, text, PDF, prezentace, data, databáze, archiv, program, zástupce, obrázek, vrstvy, kód, skript, Markdown). Malé ikony pod 30 px (kompaktní seznam) mají vyšší pruh přes celou šířku se zkrácenou zkratkou, bez symbolu. Přípona se určuje jen z textu cesty bez ohledu na velikost písmen, složené `tar.*` mají přednost. Webové adresy, neznámé přípony a RHA dostávají obecnou ikonu.
- Pathfinder: položka se zvolenou ikonou Složka zůstává složkou. U ikony Soubor se použije ikona formátu, jinak obecný soubor. Obrys a podklad stránky přebírají uživatelem zvolenou barvu. Ikona se používá v kartách všech režimů i v náhledu dialogu položky. Nic se neukládá, `links.json` zůstává ve schématu 4.
- Cache vykreslených bitmap je omezená na 96 záznamů a po naplnění se celá uvolní. Velikost se počítá v pixelech zařízení, takže následuje škálování rozvržení.

### Vývojová poznámka

Požadavek RH-080 na samostatně posuvné sidebary je zapsán v [designovém standardu](MODULE_DESIGN_GUIDELINES.md#6-umístění-a-rozložení) a v [roadmapě](ROADMAP.md). Neimplementováno.

### Nově provedené ověření

Cíleně, izolované dočasné profily, bez skutečných dat a bez síťového serveru. Běhy testů trvaly celkem asi 6 minut. Z toho jeden první běh zabral 242 s s nezjištěnou příčinou, pravděpodobně dialog dosavadní kontroly před spuštěním v původní verzi testu. Opakované úplné běhy PF-C trvají 14 s.

- `--pathfinder-pfc`, 5 testů, prošlo:
  - Skutečné cíle: existující soubor a složka, chybějící soubor a složka, nepřipojené písmeno disku hlásí Nedostupné a ne Chybí, skutečně nedosažitelná UNC cesta na rezervovaném názvu `.invalid` hlásí Nedostupné za 31–53 ms. Chyba oprávnění (ACL odepření pro aktuálního uživatele na souboru a složce) hlásí Nedostupné.
  - Poskytovatel se simulovanou pomalou sítí: cache bez nové sondy, timeout a označení kořene, žádné nové I/O na zablokovaném kořeni, limit 4 zablokovaných operací, obnova nezmnoží zablokovanou kontrolu, zotavení, zastaralý výsledek se po obnově neuloží, okamžité uvolnění.
  - UI se simulovanou sítí: nejdelší akce při blokované kontrole 52–68 ms (hledání, řazení, skupiny, překreslení). URL a příkaz se neověřují. Stav se zobrazí textem i v přístupném názvu, překreslení nespustí novou kontrolu. Stav Chybí nebrání spuštění. F5 ověří znovu bez zmnožení zablokované kontroly. Starý výsledek se po změně cíle ignoruje, `links.json` se nemění a ukončení modulu s blokovanou kontrolou trvá 1–2 ms.
  - Ikony: všech 28 formátů ve třech variantách velikosti písmen, lokálně i UNC. Složené přípony, aliasy, neznámé a prázdné přípony, URL a RHA. Rozdílné vykreslení formátů proti obecné ikoně, zvolená složka beze změny. Omezená cache.
  - Vizuální test v Shellu (26 položek): stavy a ikony ve všech režimech a `links.json` beze změny.
- Výkon: 2 000 vykreslení ikony formátu 25–41 ms oproti 268–478 ms u dosavadní obecné ikony. Ikona formátu je díky cache levnější. Překreslení dlaždic se 20 kartami (medián ze 7) 16,8 ms oproti 17,0 ms se stejnými kartami s obecnou ikonou.
- Vizuálně (lokálně v `artifacts/pfc`): katalog ikon na světlém a tmavém podkladu ve velikostech 20–84 px, tmavé dlaždice a tmavý seznam se stavy při 1280 × 820, světlý kompaktní seznam se stavy, světlý kompaktní seznam a světlé dlaždice při 980 × 720. Po kontrole doplněna čitelná zkratka u malých ikon, předtím u nich čitelnost závisela jen na barvě.
- Cílené regrese dotčených konzumentů `Form1` a `ItemCard`: `--rozcestnik-theme` 11/11 (PF-A, karty, motivy), `--pathfinder-pfb` 1/1 (pořadí, výběr, přenos, V2), `--settings-rozcestnik-b31` 5/5 (neúplné odkazy, odznak v kompaktním seznamu). Sdílená knihovna Controls má jen nový soubor. Sestavily se všichni konzumenti v Release, UI testy jiných modulů se nespouštěly.
- Neověřeno: fyzické DPI 125–200 % (prostředí má jedno nastavení, jako náhrada slouží velikosti 20–84 px v katalogu), skutečný pomalý síťový server (simulováno), fyzické tažení myší z PF-B (dál bez Radimova výsledku), spuštění publikovaného EXE (bez testovacího hooku by použil skutečný profil) a plošná regrese.

### Omezení

- Bez síťového serveru nebylo ověřeno chování, kdy server odpovídá pomalu, ale nakonec odpoví. Pokrývá ho simulace a timeout.
- Na stejném zablokovaném kořeni zůstanou všechny cíle Nedostupné, dokud blokovaná operace neskončí. Jde o záměrnou ochranu.
- Rozdíl 236/255 souborů sestavení zůstává k ověření v PF-D. PF-C ho nezměnil, protože sestavení PF-B i PF-C má 236 souborů.

### Předání PF-C

RH-019, RH-020, RH-021, RH-022, RH-053 a RH-001, RH-002 jsou dokončeny na `feature/pathfinder-modernization`. PF-C je implementován v `e7edeb8`. Kompletní Release win-x64 je v `artifacts/current` z commitu `e7edeb8`: 236 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`, publikace bez chyb a varování, před výměnou neběžel Shell ani XmlWorker. ProductVersion: Shell 0.11.0, Pathfinder 1.16.1, Controls 0.4.0, Core 0.6.0, Integration 2.1.0, Backup 2.0.0, XmlWorker 0.4.0, vše `+e7edeb8`. Verze se nemění. Pro PF-D se navrhuje Pathfinder MINOR a Controls MINOR (nový `FileTypeIcons`). Na jiném počítači je nutné sestavení zopakovat. Doporučený další krok: Radim vyzkouší `artifacts/current` (ikony, F5, tažení myší z PF-B), potom pokyn k PF-D. Bez merge, tagu a vydání. PF-D ani Scribe nebyly zahájeny.

## Závěrečný report PF-D · 14. 12. 2026

**GO pro kandidáta k vydání na pracovní větvi.** Nic nebylo vydáno. Před zahájením se lokální i vzdálená větev shodovaly na `650b8c3`. Pracovní strom obsahoval jen cizí změnu `tests/RadimHub.ImageBatch.Tests/packages.lock.json`, která zůstala necommitovaná a nedotčená. Implementace i sestavení kandidáta jsou z commitu `42da106`. Radim žádné osobní poznatky nepředal, proto nejsou zdokumentovány. Fyzické tažení myší vyzkouší sám.

### Oprava: otevírání síťových cílů

- Doložená vada: `CanAttemptOpen` volal `File.Exists` a `Directory.Exists` na UI vlákně. Pro nedosažitelnou UNC cestu tak kliknutí na kartu zamrazilo celé okno Shellu, dokud systém nevypršel.
- Oprava v `Form1`: úplné cesty, které `FolderMetadataProvider.IsNetworkPath` považuje za síťové nebo nejisté (UNC a síťová písmena disků), ověřuje `Task.Run` mimo UI vlákno.
  - Rozhodovací logika `LinkTarget.CanAttemptOpen` se nemění.
  - Dialog „Položku nelze otevřít“, spuštění i zápis historie zůstávají na UI vlákně. Historie se zapíše až po úspěšném předání ke spuštění.
  - Lokální cesty, URL a příkazy se otevírají synchronně jako dřív.
- Ochrany:
  - Opakované kliknutí na položku s probíhající kontrolou se ignoruje.
  - Současně mohou čekat nejvýše 4 kontroly, další kliknutí se ignorují.
  - Výsledek se zahodí po zavření modulu, obnově pracovního kontextu (import, obnova, přepnutí profilu), odstranění položky nebo změně či neúplnosti jejího cíle.
  - Ukončení modulu na kontrolu nečeká.
- `IsNetworkPath` se změnil z `private` na `internal`, chování je stejné.

### Rozdíl 236/255 souborů publikace

Publikace se standardním nastavením symbolů do dočasné složky z téhož commitu vytvořila přesně 255 souborů. Navíc oproti `artifacts/current` je jen 19 souborů `.pdb`, tedy symboly vlastních sestavení (Shell, Core, Contracts, Controls, Storage, Integration, Profiles, Backup, Restore, Rozcestnik.Module, Kalendar, Memoir, FileNaming, ImageConverter.Module, ImageDownloading, ImageProcessing, XmlFeedExplorer, XmlFeeds, XmlProcessing). Žádný soubor aplikace nechybí. PF-A na jiném počítači byl tedy pravděpodobně publikován bez `DebugType=None`. Rozdíl nemá funkční dopad. Dočasná publikace byla smazána.

### Návrh verzí a changelogů (nezměněno)

Ze `src` se proti `main` (`a8f1531`) změnily jen Pathfinder (`Rozcestnik.Module`) a Controls (`FileTypeIcons`). Shell, Core, Integration, Backup, XmlWorker a ostatní moduly zůstávají beze změny verze.

- **Pathfinder 1.17.0** (MINOR, nové funkce):
  - Oblíbené místo Vše, Naposledy otevřené (20 položek) a otevření umístění souboru či složky.
  - Ruční pořadí položek a skupin přetažením, výběr Ctrl/Shift a hromadný přesun, oblíbené a odstranění.
  - Nenápadné stavy Chybí a Nedostupné, ověřené mimo UI vlákno, s obnovou F5, a ikony 28 souborových formátů.
  - Otevírání síťových cílů nezamrazí okno.
- **Controls 0.5.0** (MINOR): nový veřejný katalog a renderer `FileTypeIcons`.

Změnu `<Version>` a zápis do `CHANGELOG.md` provést až při schváleném vydání.

### Omezení návratu ke starší verzi

- `links.json` zůstává ve schématu 4.
- Starší sestavení nepřijme soubor ani zálohu s řazením `manual`. Starší striktní čtečka přenosu může odmítnout pole `favorite` a `recentRank` z PF-A.
- Stávající ochrany starších verzí takový soubor nepřepíší, data se neztratí.
- Před návratem ke starší verzi stačí v nové verzi zvolit jiné řazení než Ruční pořadí. Oblíbené a historie se ve starší verzi nezobrazí. Kompatibilita se staršími čtečkami přenosu s novými poli není zaručena.

### Nově provedené ověření

Cíleně, izolované dočasné profily, bez skutečných dat a bez síťového serveru. Aktivní běh testů celkem asi 1,8 minuty, v limitu 10 minut.

- Nový test `--pathfinder-pfd` prošel (1/1, 5 s). Simulovaný pomalý síťový cíl blokoval kontrolu na bráně. Ověřeno:
  - Lokální cíl se otevře synchronně a zapíše historii.
  - Kliknutí na síťový cíl vrátí řízení za méně než 200 ms a UI zůstává odezvové.
  - Opakované kliknutí neprovede druhou kontrolu.
  - Před uvolněním není spuštění ani historie. Po uvolnění proběhne právě jedno spuštění a zápis historie.
  - Upravená položka i obnova pracovního kontextu výsledek zahodí.
  - Chybějící cíl zobrazí dialog a nespustí se.
  - Čekající kontroly jsou omezeny na 4.
  - Ukončení modulu s blokovanou kontrolou trvá pod 1 s a později už nic nespustí.
- Dva první běhy nového testu selhaly na chybách testu: výchozí pohled Oblíbené neobsahoval položku a obnova kontextu přepnula pohled. Kód se kvůli tomu neměnil.
- Cílené regrese dotčeného `Form1` (celkem 58 s), všechny prošly:
  - `--rozcestnik-theme` 11/11
  - `--pathfinder-pfb` 1/1
  - `--pathfinder-pfc` 5/5
  - `--settings-rozcestnik-b31` 5/5
- Konzumenti Controls se sestavili v rámci kompletní Release publikace bez chyb a varování.
- Nový publikovaný smoke test `--pathfinder-published` prošel (1/1, 8 s).
  - Postup: publikovaný `artifacts/current/RadimHub.Shell.exe` se spustil přes stávající startup hook s izolovaným profilem a otevřel Pathfinder. Test ověřil, že modul používá izolovaný `links.json`, pořídil snímek a Shell se čistě ukončil přes nabídku v tray s návratovým kódem 0. Žádný proces nezůstal.
  - Snímek je lokálně v `artifacts/pfd/published`: Pathfinder v1.16.1, tmavý motiv, prázdné Oblíbené, rozložení v pořádku.
- Převzato bez opakování: výsledky PF-A, PF-B a PF-C pro nezměněný kód, včetně vizuálních kontrol. Změna PF-D nemá vlastní vizuální prvek, dialog je dosavadní.
- Neověřeno:
  - fyzické tažení myší (vyzkouší Radim)
  - skutečný pomalý síťový server (pouze simulace)
  - fyzické DPI mimo 100 %
  - plošná regrese (schválená výjimka)
  - starší externí sestavení při návratu verze

## Závěrečný report PF-RELEASE · 15. 12. 2026

**Vydáno.** Pathfinder 1.16.1 → 1.17.0, Controls 0.4.0 → 0.5.0. Ostatní komponenty beze změny verze: Shell 0.11.0, Core 0.6.0, Contracts 0.2.0, Integration 2.1.0, Backup 2.0.0, Restore 1.1.0, Storage 1.0.0, Profiles 1.1.0, Prism 0.8.0, Synapse 0.7.0, XmlWorker 0.4.0, Calendar 0.6.1, Memoir 0.1.0.

- Výchozí stav odpovídal zadání: lokální i vzdálený `main` `a8f1531`, pracovní větev `533cac2`, pull nebyl potřeba. Cizí změna `tests/RadimHub.ImageBatch.Tests/packages.lock.json` zůstala necommitovaná a nedotčená.
- Mezi kandidátem PF-D `42da106` a `533cac2` se změnila jen dokumentace (`docs/`: SET-01 až SET-12, RH-080, roadmapa). PNG experiment (`1defeb0`, `75a0d3b`) je v historii zachován a revert `533cac2` vrátil kód, testy i assety bajtově do stavu `42da106`. Původní SVG artworky platí.
- Commit `5709cbe` zvýšil verze, doplnil changelogy a do publikovaného smoke testu přidal snímek Domů. Jiný kód se nezměnil.
- Sestavení: kompletní Release win-x64 z `5709cbe`, framework-dependent, bez symbolů, bez chyb a varování (asi 1,5 minuty).

### Nově provedené ověření

Aktivní běh testů asi 10 s, izolovaný dočasný profil, bez skutečných dat.

- `--pathfinder-published` proti `artifacts/current/RadimHub.Shell.exe` prošel (1/1, 10 s). Modul použil izolovaný `links.json`, Shell se čistě ukončil přes nabídku v tray s návratovým kódem 0 a žádný proces nezůstal.
- Vizuální kontrola po rollbacku PNG ze snímků v `artifacts/pf-release/published`:
  - Domů: karty Prism, Synapse, Pathfinder, Calendar a Memoir mají původní vektorové artworky, verze karet odpovídají csproj (Pathfinder v1.17.0).
  - Pathfinder: vektorový kompas v postranním panelu, tmavý motiv, stavová lišta „Pathfinder · v1.17.0“, rozložení shodné se snímkem PF-D.
  - Pozorování: pod prázdným seznamem je na obou snímcích (PF-D i nyní) světlý vodorovný pruh, pravděpodobně posuvník panelu dlaždic vykreslený při snímání přes `DrawToBitmap`. Vydání ho nemění. Ve skutečném okně nebyl ověřen.
- Převzato bez opakování (kód shodný s `42da106`): cílené testy PF-A až PF-D včetně `--pathfinder-pfd`, `--rozcestnik-theme`, `--pathfinder-pfb`, `--pathfinder-pfc`, `--settings-rozcestnik-b31` a sestavení konzumentů Controls.
- Neověřeno: fyzické tažení myší, skutečný pomalý síťový server (jen simulace), fyzické DPI mimo 100 %, plošná regrese (schválená výjimka), starší externí sestavení při návratu verze. Omezení návratu ke starší verzi viz PF-D.

## Stav předání

Modernizace Pathfinderu (PF-A až PF-D: RH-001, RH-002, RH-019, RH-020, RH-021, RH-022, RH-053 a oprava otevírání síťových cílů) je vydána jako Pathfinder 1.17.0 a Controls 0.5.0 a sloučena merge commitem do `main` bez přepisu historie.

Kompletní Release win-x64 je v `artifacts/current` z commitu `5709cbe` (kód je shodný s výsledným `main`, další commity mění jen dokumentaci):

- 236 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`
- publikace bez chyb a varování, před výměnou neběžel žádný proces RadimHubu
- ProductVersion: Shell 0.11.0, Pathfinder 1.17.0, Controls 0.5.0, Core 0.6.0, Integration 2.1.0, Backup 2.0.0, XmlWorker 0.4.0, vše `+5709cbe`

Na jiném počítači je nutné sestavení zopakovat. RH-068, RH-080 a náhrada části cesty zůstávají v backlogu. Doporučený další krok: Radim v běžném provozu vyzkouší fyzické tažení myší a skutečné síťové odkazy. Scribe ani modernizace Nastavení nebyly zahájeny.
