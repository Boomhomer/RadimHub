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
