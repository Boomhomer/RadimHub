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

## Stav předání

RH-001, RH-002 a RH-020 dokončeny společně na `feature/pathfinder-modernization`. Po kontrole procesů připraven kompletní Release win-x64 v `artifacts/current` (255 souborů včetně `RadimHub.Shell.exe` a `XmlWorker/RadimHub.XmlWorker.exe`). Na jiném počítači je nutné sestavení zopakovat. Ověřeny nezměněné verze Pathfinder 1.16.1, Shell 0.11.0, Core 0.6.0, Integration 2.1.0 a Backup 2.0.0. Nové funkce Pathfinderu patří k budoucímu zvýšení MINOR v PF-D. Bez vydání, tagu a merge. V PF-A nezbývá rozpracovaná funkce. Vyčkat na pokyn k PF-B.
