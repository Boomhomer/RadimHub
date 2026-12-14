# Modernizace Pathfinderu

Po vydání RH-071 má přednost modernizace Pathfinderu, po ní Scribe. Výchozí `main` je `a8f1531` s Pathfinderem 1.16.1 a Shellem 0.11.0.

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

## Stav předání

RH-019 a RH-022 jsou dokončeny na `feature/pathfinder-modernization` (implementace `6831178`), společně s PF-A. Kompletní Release win-x64 je v `artifacts/current` z commitu `6831178`: 236 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`, publikace bez chyb a varování, před výměnou neběžel žádný proces RadimHubu. Počet souborů se liší od 255 v PF-A na jiném počítači, rozdíl nebyl zkoumán. ProductVersion: Shell 0.11.0, Pathfinder 1.16.1, Core 0.6.0, Integration 2.1.0, Backup 2.0.0, XmlWorker 0.4.0, vše `+6831178`. Verze se nemění, nové funkce Pathfinderu patří k plánovanému zvýšení MINOR v PF-D. Na jiném počítači je nutné sestavení zopakovat. Doporučený další krok: Radim si vyzkouší skutečné tažení myší v `artifacts/current`, potom pokyn k PF-C. Bez merge, tagu a vydání. PF-C, PF-D, RH-068 ani Scribe nebyly zahájeny.
