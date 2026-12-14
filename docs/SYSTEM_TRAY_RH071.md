# System Tray (RH-071)

## ST-00 – Sjednocení velikosti modulových karet

Schválený přípravný blok na `feature/system-tray` z `main` (`cb4211a`). Na Domů mají aktivní i připravované karty sdílet rozměry ve všech čtyřech rozloženích, třech velikostech a stylech Classic, Watermark a Compact. Připravované karty zůstanou neaktivní, skrytelné, tlumené, s přerušovaným okrajem, vlastní ikonou, názvem a textem „Připravujeme“. Zachovat kategorie, InfoCenter, nástěnku Memoiru a hodiny.

Cílené ověření do pěti minut mimo sestavení včetně vizuální kontroly reprezentativních kombinací v obou motivech. Připravit celý Release win-x64 v `artifacts/current`, commit a push na pracovní větev. Bez plošné regrese, změny verzí, merge, ST-A a implementace System Tray.

## Stav předání

### Závěrečný report ST-00 · 14. 12. 2026

ST-00 dokončeno. Shell předává oběma typům karet společné `HomeCardMetrics`. V mřížce a seznamech používají stejné sloupce i výšku včetně snížené výšky při otevřeném InfoCentru ve dvousloupcové mřížce. Dock měří nejširší viditelnou kartu napříč kategoriemi. Skryté připravované karty do měření nevstupují. Větší karty mohou vyžadovat více svislého posouvání.

Nově provedeno v limitu pěti minut mimo sestavení, bez převzatých výsledků. Změnil se pouze vzhled a rozmístění karet Shellu, proto ověření pokrylo Domů a sousední prvky.

- Release testovací aplikace po opravě kolize názvu lokální proměnné v Docku prošel bez chyb a upozornění.
- `--memoir --only ST-00:` prošel. Izolované okno 1280 × 860, pět modulů, Nastavení, šest připravovaných karet, InfoCenter a tři připnuté poznámky. Ve 72 kombinacích (4 rozložení × 3 velikosti × 3 styly × 2 motivy) souhlasily velikosti, karty se nepřekrývaly s ostatními prvky včetně hodin a prošla kontrola nástěnky. Skrytí ověřeno ve všech rozloženích v obou motivech.
- `--radimnexus --only "UI RN-01: placeholders"` prošel včetně neaktivity, přístupnosti a vynechání z pořadí Tab. Oba testy dohromady trvaly přibližně 16 sekund.
- Vizuálně zkontrolovány čtyři snímky v `artifacts/st00/`. Classic Grid se standardní velikostí a stylem Classic a Dock s nejmenší velikostí a stylem Compact ve světlém motivu. Dashboard s Watermark a Editorial s Classic ve velké velikosti v tmavém motivu. Vlastní ikony, názvy, označení a přerušované okraje jsou čitelné.
- Kompletní Release win-x64 v `artifacts/current/RadimHub.Shell.exe`. SHA-256 všech 255 souborů souhlasí s výstupem publikace včetně XML workeru. Git sestavení ani snímky nepřenáší, na jiném počítači je nutné nové sestavení.

Bez známé blokující vady. Další DPI, všechna rozlišení ani plošná regrese nebyly testovány. Datové zdroje InfoCentra nebyly předmětem ověření. Přípravná úprava Shellu se samostatně nevydává, verze zůstávají beze změny. Dalším krokem je osobní vyzkoušení. ST-A ani implementace System Tray nebyly zahájeny.

## Schválený rozsah ST-A a ST-B · 14. 12. 2026

Navazujeme na ST-00 (`9007ed1`). ST-A přidá jednu WinForms NotifyIcon RadimNexusu s nabídkou Otevřít, Přehled úloh, Nastavení a Ukončit. Zachovat aktivaci a zkratku Pathfinderu, samostatného hostitele, jednu instanci, stav okna a bezpečné uvolnění.
ST-B přidá Obecné vedle výchozího Vzhledu. Nezávislé volby minimalizace, zavření do tray, skrytého startu a spuštění po přihlášení budou vypnuté. První tři patří do nastavení Shellu a zálohy, poslední jen k uživateli Windows. Skrytí musí zachovat záložky, editory, úlohy, ukládání a automatiku V2. Skutečné ukončení zachová stávající ochrany, řízený restart a ukončení Windows se nesmí změnit na skrytí.

Na každý blok nejvýše deset minut aktivního cíleného ověřování mimo sestavení. Izolované profily, malé vzorky, vizuální kontrola obou motivů, běžného a menšího okna, test autostartu mimo osobní registr. Akceptace vyžaduje funkční ovládání v celém Release win-x64 s XmlWorkerem a zachování práce při skrytí. Bez nových služeb, úloh, oznámení, změn enginu záloh, plošné regrese, vydání, verzování a ST-C. Schváleny průběžné commity a push pouze na `feature/system-tray`.

### Stav předání ST-A

Společnou ikonu a nabídku vlastní MainForm. Aktivace druhou instancí, nabídkou i z Pathfinderu obnovuje totéž okno. Přehled úloh používá dialog stavového řádku, Nastavení původní záložku. ShellComposition předává Pathfinderu informaci o vlastnictví ikony. Pathfinder v tomto režimu neskrývá okno při minimalizaci, zachovává Escape, aktivaci a jedinou registraci Ctrl+Alt+mezerník. Samostatný režim má dál původní ikonu.

Release sestavení testů bez chyb. Izolovaný test `--memoir --only ST-A:` prošel v limitu 10 minut. Ověřena viditelnost ikon v kódu, minimalizace s otevřeným Pathfinderem, návrat přes nabídku i simulovaný dvojklik, normální i maximalizované okno, Nastavení, dialog úloh, WM_HOTKEY s fokusem Pathfinderu a skutečné zavření s uvolněním ikony a nabídky. Po opravě zachycení samostatné nabídky vizuálně zkontrolovány snímky `artifacts/tray/menu-{light,dark}.png` při 1280 × 860 a 900 × 640. Izolovaný profil neregistruje globální klávesu. Fyzický stisk, přidělení zkratky ve Windows, počet ikon v Průzkumníku a samostatný hostitel nebyly ověřeny ručně. Zbývá ST-B a společné lokální sestavení.

### Závěrečný report a stav předání ST-A a ST-B · 14. 12. 2026

ST-A (`4df9dd0`) a ST-B dokončeny na `feature/system-tray`. V Nastavení zůstává výchozí Vzhled. Obecné obsahuje čtyři nezávislé volby, ve výchozím stavu vypnuté. Dvojklik obnoví stávající okno. Pro skutečný konec při zapnutém skrývání slouží Ukončit RadimNexus.

- ShellSettingsStore ukládá tři přenositelné volby do nepovinného pole `tray`. Záloha Shellu je přenáší ve skupině Okno včetně náhledu a řešení konfliktů. Při výchozím nastavení se pole vynechá. Starší Shell neznámé pole odmítá, před případným návratem vypněte tři volby chování okna. Zálohovací engine se nezměnil.
- Přihlášení používá hodnotu RadimNexus v HKCU Run s cestou aktuálního EXE v uvozovkách. Jiný příkaz v téže hodnotě se nepřepíše ani neodstraní. Zápis se čte zpět a chyba se zobrazí u volby. Po přemístění EXE může původní záznam vyžadovat vypnutí v původním umístění. Volba se nezálohuje.
- Skrytí zachovává editory a pracovní kontext. Časovač stavové lišty se při skrytí zastaví, při zobrazení se stav obnoví. Plánovač V2 startuje již při vytvoření Shellu. Upozornění při zotavení dostane přednost před skrytým startem. Skrytí při zavření platí jen pro uživatelské zavření mimo skutečné ukončení a řízenou obnovu. Ukončení z nabídky nejprve obnoví okno pro dialogy a pokračuje stávající cestou kontroly konceptu, zastavení práce, uložení a uvolnění zdrojů.

**Nová cílená ověření** se vešla do deseti minut aktivní kontroly na každý blok mimo sestavení. Rozsah vychází ze změn v okně, Pathfinderu, nastavení a přenosu skupiny Okno. Bez plošné regrese.

- Release testů bez chyb a upozornění. `--memoir --only ST-A:` prošel znovu i po ST-B. `--settings-ui --only ST-B:` ověřil odmítnutí ukončení ze skrytého okna s neuloženým profilem. Okno i koncept zůstaly dostupné.
- `--memoir --only ST-B:` prošel nad izolovaným Shellem. Výchozí volby, jejich změny, samostatná minimalizace a zavření, maximalizovaný návrat, čtyři záložky (Nastavení, Calendar, Pathfinder, Memoir), Domů se shodnými kartami ST-00, tři připnuté poznámky a uložení změny při skrytí. Testovací náhrada registru ověřila přesný příkaz, odebrání, chybu zápisu a ochranu cizího příkazu.
- Malá záloha V2 pouze pro Shell. První běh testu vynechal ověření zdroje, náhled byl správně odmítnut. Po doplnění Verify prošly publikace, ověření, náhled, obnova, řízené ukončení při zapnutém zavření do tray a nový Shell nad stejným profilem. Obnovily se tři volby okna, autostart zůstal vypnutý. Při skrytém startu skutečný časovač se zkrácenou první kontrolou vytvořil jednu kompletní automatickou zálohu Shellu. Otevření a následné ukončení ze skrytého stavu prošlo.
- Vizuálně zkontrolovány Obecné v tmavém běžném a světlém menším okně 900 × 640, včetně zachovaných záložek. Snímky jsou v `artifacts/tray/general-{dark,light}.png`. ST-00 ověřen cíleně po návratu Domů, původní matici jsme neopakovali.
- Před publikací neběžel Shell ani XmlWorker. Kompletní Release win-x64 v `artifacts/current` obsahuje 255 souborů včetně XmlWorkeru. Publikovaný `RadimHub.Shell.exe` s izolovaným profilem přes stávající testovací startup hook nastartoval skrytě, druhé spuštění zobrazilo okno v původním procesu, oba skončily s kódem 0. Sestavení ani snímky Git nepřenáší.

**Omezení.** Bez skutečného přihlášení, změn osobního registru, odhlášení či vypnutí Windows. Větev ukončení Windows ověřena čtením kódu. Řízená obnova byla ověřena v testovacím hostiteli s novou kompozicí, bez spuštění následníka po skutečné obnově v publikovaném EXE. Fyzická interakce s ikonou v Průzkumníku, globální stisk zkratky, další DPI a dlouhodobý provoz zůstávají neověřené. Bez známé blokující vady.

Shell, Pathfinder, Core a Integration zůstávají na stávajících verzích podle zadání. Bez vydání, tagu a merge. ST-C nezahájeno. Nejbližší krok je Radimovo osobní vyzkoušení `artifacts/current/RadimHub.Shell.exe`.
