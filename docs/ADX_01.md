# ADX-01 – Domovská obrazovka

**Uzavřeno 13. 12. 2026 v [řádném vydání ADX](ADX_03.md).** Níže je původní předání pracovního sestavení.

Schváleno 13. 12. 2026 podle [RH-072, § 0](ADAPTIVE_DESKTOP_EXPERIENCE.md). Na feature/adx upravit Domů ve WinForms Shellu ve směru Professional Workspace. Odstranit prezentační hlavičku, zachovat navigaci, záložky, stav, hodiny a čtyři rozložení. Nad skutečným katalogem nabídnout tematické skupiny, Classic, Watermark a Compact, tři velikosti, průhlednost artworku a skrytí připravovaných položek. Použít stávající Vzhled a úložiště. Bez změn modulů, záloh, verzí, InfoCenter a dalších etap.

Akceptace vyžaduje funkční Release win-x64 v artifacts/current pro osobní vyzkoušení. Cílené ověření do 10 minut mimo sestavení na izolovaném profilu se skutečným katalogem, oba motivy, běžné a maximalizované okno, reprezentativní DPI, rozložení, styly, klávesnice, otevření modulu, skrytí a restart. Bez plošné regrese. Schválen commit a push na feature/adx.

## Schválené opravy F01–F03

Po osobním vyzkoušení 2483883 uživatel schválil přesun neaktivních karet přímo do kategorií s popiskem Připravujeme a možností skrytí (F01), kartu Nastavení ve skupině Systém otevírající stávající obrazovku (F02) a bezprostřední použití vybraného rozložení se zachováním záložek a volby po restartu (F03). Uživatel výslovně potvrdil odstranění obou tlačítek Použít rozložení a Použít vzhled karet a okamžité uložení všech těchto voleb. Cílené ověření oprav do 10 minut na izolovaných datech, bez další etapy.

## Stav předání

F01–F03 dokončeny 13. 12. 2026 na feature/adx. Čtyři moduly a šest připravovaných položek sdílejí kategorie. Po skrytí zmizí i skupiny bez dostupných položek. Karta Systém → Nastavení používá stejnou instanci jako horní navigace. V nižších oknech může být nutné posunout obsah svisle.

F03 na 2483883 reprodukováno myší. Výběr Dashboardu vyvolal SelectionChanged, ale obsluha jen aktualizovala popisek a povolila tlačítko. Po návratu zůstal Classic Grid. S potvrzením se Dock přestavěl správně. Nově výběr volá stávající změnu rozložení přímo. Po změně rozložení se fokus z přesunuté karty vrátí na Domů, aby neskryl přehled posunem. Uživatelská změna každé volby karet se ukládá přes SelectionChangeCommitted. Načítání předvoleb ji nevyvolá. Samostatná volba barevného motivu zůstává beze změny.

- Nově prošly LayoutSettingsUi, Placeholders a HomeLayout (8,7 s). Izolovaný běh publikovaného Shellu přes ShellComposition včetně restartu (26,3 s) ověřil přechody Classic → Dashboard → Dock → Editorial → Classic, tři styly, oba motivy, kartu Nastavení, neaktivitu, skrytí a zachování obou instancí i pořadí záložek Calendar a Prism. Nový proces načetl Editorial, Compact, Velké, 25 % a skryté připravované položky. Dřívější pokusy testovacího hostu vyžadovaly úpravu simulace kliknutí a vyčkání na asynchronní ukončení. Ověření do 10 minut. Bez plné regrese, přenosu mezi monitory a zkoušky rozepsaného dokumentu.
- Poslední přírůstkové sestavení Release win-x64 5,3 s, testovací projekt 9,2 s. Před výměnou Shell ani worker neběžely, SHA-256 všech 235 souborů v artifacts/current souhlasí. Spustit artifacts/current/RadimHub.Shell.exe. Snímky jsou lokálně v artifacts/adxfix/screens/ (classic, dashboard, dock, editorial, choices, hidden, restart). Na jiném počítači je nutné nové sestavení. Pracovní opravy Shellu bez vydání a změny verze. Další krok je osobní vyzkoušení.

### Původní předání 2483883 před opravami

Classic Grid seskupuje 4 dostupné a 6 neaktivních položek podle skutečného katalogu. Další rozložení používají stejné pořadí a vlastní přehledy. V Nastavení → Vzhled je pod výběrem rozložení tlačítko Použít vzhled karet. Výchozí volby jsou Classic, Standardní, 0 % průhlednosti a kompaktní Připravujeme. Watermark má navíc vlastní základní ztlumení.

- Release win-x64, framework-dependent, zamčené závislosti, včetně XmlWorker. První pokus o sestavení zastavila kolize názvu Compact, opraveno. Poslední přírůstkové sestavení Shellu trvalo 4,5 s a testovacího projektu 7,7 s. Verze Core a Shellu zůstávají beze změny, jde o pracovní sestavení k vyzkoušení.
- Cílené ověření do 10 minut včetně prohlédnutí snímků. Prošly AdaptiveRules včetně serializace voleb, TwoCards, HomeLayout a Placeholders. Opraveno oříznutí přehledu po načtení dat, výška výchozí mřížky a limit sloupců v nízkém okně. Po opravách ověřeno znovu.
- Izolovaný lokální host spustil MainForm z publikovaného Shellu přes ShellComposition. Ověřeny oba motivy, 840 × 600 s posunem k hodinám, 1180 × 780, 1920 × 685, maximalizace na 2560 × 1440, čtyři rozložení, tři styly i velikosti, změny průhlednosti, neaktivní položky a skrytí. Enter otevřel Calendar, po návratu zůstala záložka, mezerník ovládal výběr rozložení. Nový proces načetl Editorial Workspace, Compact, Velké, 25 %, skryté Připravujeme a světlý motiv. Finální průchod včetně restartu trval 29 s.
- Fyzické DPI 100 %, zvýšené měřítko Domů 125 % přes ScaleOverride. Přesun mezi fyzickými monitory ani plná regrese neproběhly. Známé starší testy hlavičky Pathfinderu a velikosti monitoru nebyly potřeba. PF-01 zůstává v backlogu.
- Původní nastavení je čitelné. Nové volby jsou lokální v nepovinném poli cards. Starší Shell neznámé pole odmítá, před případným návratem je nutné použít výchozí volby karet, čímž se pole vynechá. Přenos těchto nových voleb v zálohách není součástí tohoto bloku.
- Lokálně spustit artifacts/current/RadimHub.Shell.exe. Skutečné snímky v artifacts/adx01/screens/ zahrnují classic.png, watermark.png, compact.png, dashboard.png, dock.png, editorial.png a settings.png. Git nepřenáší artifacts, na jiném počítači je nutné nové sestavení.

Další krok je Radimovo osobní vyzkoušení. Bez merge, vydání nebo zahájení dalších bloků.
