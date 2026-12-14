# System Tray (RH-071)

**Vydáno a uzavřeno 14. 12. 2026.** [Závěrečný report vydání](#závěrečný-report-vydání-a-stav-předání) zahrnuje ST-00 až ST-C.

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

## ST-C – praktické dokončení a kandidát vydání · 14. 12. 2026

Výchozí stav `feature/system-tray` na `a28ac16`. Zachovat ST-00, ST-A i ST-B, opravit jen doložené vady běžného použití nebo ochrany dat. Konkrétní poznatky z Radimova osobního vyzkoušení nebyly předány.

Radim výslovně schválil pro ST-C výjimku z úplné předvydávací regrese a nejvýše deset minut aktivního cíleného ověřování mimo sestavení. Použít malé izolované profily, stávající testy a pokud možno ověřit i skutečného následníka po obnově V2. Zachovat osobní data a registr. Připravit celý Release win-x64 s XmlWorkerem, doložit nové i převzaté výsledky, omezení, GO/NO-GO, návrhy verzí a changelogů vůči main. Aktualizovat index a roadmapu. Commit a push pouze na pracovní větev. Bez změny verzí, merge, tagu, vydání nebo zahájení Scribe.

### Stav předání a závěrečný report ST-C

**GO pro předání kandidáta.** Následné schválení vydání je zaznamenáno níže. Výchozí `main` je `cb4211a`, navazují ST-00 `9007ed1`, ST-A `4df9dd0` a ST-B `a28ac16`. ST-C doplňuje pouze dokumentaci a jeden scénář stávajícího testu publikované aplikace. Nenašla se vada vyžadující změnu produktového kódu ani UI. Osobní ověření Radimem není doloženo.

**Sestavení.** Před publikací neběžel Shell ani XmlWorker. Kompletní Release win-x64 v `artifacts/current` má 255 souborů včetně `XmlWorker/RadimHub.XmlWorker.exe`. Spouští se `artifacts/current/RadimHub.Shell.exe`. U všech čtyř dotčených knihoven i Backup souhlasí ProductVersion s verzí projektu a zdrojovým commitem `a28ac16788e02d9241dccef96f049ae78bbfec52`. Git lokální sestavení nepřenáší.

**Nová ověření.** Od zahájení kontroly diffu do dokončení kontrol uplynulo méně než šest minut i se sestavováním. Limit deseti minut aktivního ověřování mimo build byl dodržen. Plošná regrese se schválenou výjimkou neproběhla. Rizikem zůstávají chyby mimo cílené scénáře.

- `--memoir --only "ST-A:|ST-B:"` prošly oba testy. Jeden Shell, nabídka, simulovaný dvojklik, návrat přes WM_HOTKEY Pathfinderu, zachování čtyř záložek, tři připnuté poznámky, zápis Memoiru při skrytí, ověření rozměrů karet po návratu Domů, vypnuté výchozí volby, obnova tří předvoleb a jedna kompletní automatická záloha při skrytém startu. Testovací náhrada autostartu pokryla uvozovky, zápis, smazání, chybu i ochranu cizího příkazu. Osobní registr se nepoužil.
- `--settings-ui --only ST-B:` prošel. Odmítnutí ukončení ze skrytého okna ponechalo koncept i okno dostupné. Skutečné ukončení přes nabídku a uvolnění ikony ověřil ST-A.
- Publikované EXE spuštěno s izolovanými daty. Skrytý start bez viditelného hlavního okna, druhé spuštění zobrazilo okno v původním procesu 15560. Oba procesy skončily s kódem 0.
- Skutečný restart publikovaného EXE přes stávající startup hook se scénářem `tray-restart`. První pokus skončil před aplikací obnovy, protože test neotevřel stránky záloh. Po opravě testu proběhla záloha samotného Shellu, změna Classic Grid na Dock, ověření archivu, náhled a potvrzená obnova V2. Při zapnutém zavírání do tray původní proces 3012 skončil s kódem 0 a spustil skutečného následníka 5864. Ten načetl Classic Grid i volbu zavírání, při zavření se skryl a následně skončil přes nabídku. Test řídil obnovu přes produkční V2Live, bez ručního proklikání průvodce.

**Převzaté výsledky.** Ze ST-00 přebíráme kontrolu rozměrů v 72 kombinacích a snímky čtyř rozložení. Od `9007ed1` zůstaly HubHome, ModuleCard, PlannedModules, výpočet rozměrů i metoda HomeCardSizes stejné. Izolovaný Pathfinder se při kontrole karet neotevírá. Projekty, závislosti a prostředí téhož počítače se SDK 10.0.403 zůstaly stejné. Návrat Domů byl ověřen znovu. Ze ST-A/B přebíráme vizuální kontrolu nabídky a Obecných v obou motivech na stejném stroji. Od `a28ac16` se nezměnil žádný soubor v `src` ani závislosti. Další vizuální matice se neopakovala.

**Sestavení konzumentů a známá omezení.** Prošly Shell, Integration, RadimHub.Tests, RadimHub.Backup.Compatibility.Tests a e2/Probe. ImageBatch.Tests odmítl v uzamčeném režimu starší závislosti Backup (NU1004), s dočasným lock souborem v artifacts se sestavil. Původní lock soubor zůstal beze změny. Historický `prototypes/BackupV2.Compatibility` mimo řešení se nesestavil (šest CS1061). Už v main používá v Program.cs metody ExportManualAsync, Validate a ValidateFile, které jsou v BackupEngine interní a prototyp nemá přístup. Diff vůči main je pro prototyp, Backup, ImageBatch.Tests i projektové soubory prázdný. Ani jedno omezení nebrání sestavení či běhu kandidáta. Žádné zásahy do těchto projektů.

Neověřeny zůstávají fyzický stisk zkratky, interakce s ikonou v Průzkumníku, samostatný hostitel Pathfinderu, skutečný autostart, přihlášení, odhlášení a vypnutí Windows. Ve zdroji je skrytí omezeno na UserClosing mimo řízené ukončení a restart. Před návratem ke starší verzi vypněte tři volby chování okna kvůli poli `tray`. Autostart je místní a při přemístění EXE jej nejprve vypněte v původním umístění.

### Verze a texty changelogů schválené k vydání

Radim schválil následující změny proti `main` na `cb4211a`. Každá komponenta má vlastní verzi v projektu a odpovídající záznam v changelogu.

| Projekt | Původní → vydaná | Důvod | Záznam |
| --- | --- | --- | --- |
| RadimHub.Shell.csproj | 0.10.0 → 0.11.0 | MINOR, nové ovládání aplikace | Společná ikona RadimNexusu umožňuje obnovit okno, otevřít úlohy a Nastavení nebo aplikaci ukončit. V Obecných lze zapnout skrývání při minimalizaci či zavření, skrytý start a spuštění po přihlášení. Připravované karty mají stejné rozměry jako aktivní. |
| Rozcestnik.Module.csproj (Pathfinder) | 1.16.0 → 1.16.1 | PATCH, přizpůsobení hostiteli | V RadimNexusu přebírá ikonu a minimalizaci Shell. Pathfinder zachovává aktivaci přes Ctrl+Alt+mezerník a samostatný režim. |
| RadimHub.Core.csproj | 0.5.0 → 0.6.0 | MINOR, rozšíření předvoleb | Nastavení Shellu ukládá tři volby chování okna. Při výchozích hodnotách se nové pole vynechá. |
| RadimHub.Integration.csproj | 2.0.0 → 2.1.0 | MINOR, nový přenos předvoleb | Záloha a obnova skupiny Okno přenášejí minimalizaci, zavření do systémové oblasti a skrytý start. Spuštění po přihlášení zůstává místní. |

Backup 2.0.0 zůstává beze změn.

## Vydání RH-071 včetně ST-00 · 14. 12. 2026

Radim schválil vydání ST-00 až ST-C, všechny čtyři verze a texty changelogů, commit, merge do `main` a push. Výjimka z úplné regrese zůstává v platnosti. Finální ověření zahrnuje verze publikovaných sestavení a základní spuštění EXE. Známé problémy pomocných projektů evidujeme v [technickém backlogu](ROADMAP.md#technický-dluh-a-kvalifikace) bez oprav.

### Závěrečný report vydání a stav předání

**RH-071 je uzavřeno.** Vydání z větve `feature/system-tray` do `main` zahrnuje ST-00 (`9007ed1`), ST-A (`4df9dd0`), ST-B (`a28ac16`), ST-C (`5dc85dc`) a verzování (`f6273b3`). Vydané komponenty jsou Shell 0.11.0, Pathfinder 1.16.1, Core 0.6.0 a Integration 2.1.0. Každá má záznam v příslušném CHANGELOG.md. Backup zůstává na 2.0.0.

**Nově ověřeno při vydání.** Před publikací neběžel Shell ani XmlWorker. Kompletní Release win-x64 s 255 soubory včetně XmlWorkeru je v `artifacts/current`. U Shellu a XmlWorkeru byly ověřeny EXE i DLL, u Pathfinderu, Core, Integration a Backup příslušné DLL. ProductVersion odpovídá hodnotám v projektech a commitu `f6273b3cb6bdabb926c23f1d30624a227c109fe1`. XmlWorker zůstal na 0.4.0. Finální `artifacts/current/RadimHub.Shell.exe` byl spuštěn přes stávající testovací hook. Na izolovaném profilu se zobrazilo reagující okno RadimNexus a proces se řádně ukončil s kódem 0. Git sestavení nepřenáší, na jiném počítači je nutné sestavit Release znovu.

**Převzaté výsledky a omezení.** Od ST-C se v `src` změnila pouze čtyři čísla verzí a odpovídající changelogy. Funkční kód, závislosti a prostředí se SDK 10.0.403 zůstaly stejné. Proto platí výsledky i neověřené oblasti popsané u ST-C. Funkční testy jsme neopakovali a úplná regrese se schválenou výjimkou neproběhla. NU1004 a CS1061 zůstávají otevřené v technickém backlogu. Bez známé vady bránící vydání. Scribe nebyl zahájen.
