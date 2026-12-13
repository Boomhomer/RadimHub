# ADX-01 – Domovská obrazovka

Schváleno 13. 12. 2026 podle [RH-072, § 0](ADAPTIVE_DESKTOP_EXPERIENCE.md). Na feature/adx upravit Domů ve WinForms Shellu ve směru Professional Workspace. Odstranit prezentační hlavičku, zachovat navigaci, záložky, stav, hodiny a čtyři rozložení. Nad skutečným katalogem nabídnout tematické skupiny, Classic, Watermark a Compact, tři velikosti, průhlednost artworku a skrytí připravovaných položek. Použít stávající Vzhled a úložiště. Bez změn modulů, záloh, verzí, InfoCenter a dalších etap.

Akceptace vyžaduje funkční Release win-x64 v artifacts/current pro osobní vyzkoušení. Cílené ověření do 10 minut mimo sestavení na izolovaném profilu se skutečným katalogem, oba motivy, běžné a maximalizované okno, reprezentativní DPI, rozložení, styly, klávesnice, otevření modulu, skrytí a restart. Bez plošné regrese. Schválen commit a push na feature/adx.

## Stav předání

Hotovo 13. 12. 2026 na feature/adx. Classic Grid seskupuje 4 dostupné a 6 neaktivních položek podle skutečného katalogu. Další rozložení používají stejné pořadí a vlastní přehledy. V Nastavení → Vzhled je pod výběrem rozložení tlačítko Použít vzhled karet. Výchozí volby jsou Classic, Standardní, 0 % průhlednosti a kompaktní Připravujeme. Watermark má navíc vlastní základní ztlumení.

- Release win-x64, framework-dependent, zamčené závislosti, včetně XmlWorker. První pokus o sestavení zastavila kolize názvu Compact, opraveno. Poslední přírůstkové sestavení Shellu trvalo 4,5 s a testovacího projektu 7,7 s. Verze Core a Shellu zůstávají beze změny, jde o pracovní sestavení k vyzkoušení.
- Cílené ověření do 10 minut včetně prohlédnutí snímků. Prošly AdaptiveRules včetně serializace voleb, TwoCards, HomeLayout a Placeholders. Opraveno oříznutí přehledu po načtení dat, výška výchozí mřížky a limit sloupců v nízkém okně. Po opravách ověřeno znovu.
- Izolovaný lokální host spustil MainForm z publikovaného Shellu přes ShellComposition. Ověřeny oba motivy, 840 × 600 s posunem k hodinám, 1180 × 780, 1920 × 685, maximalizace na 2560 × 1440, čtyři rozložení, tři styly i velikosti, změny průhlednosti, neaktivní položky a skrytí. Enter otevřel Calendar, po návratu zůstala záložka, mezerník ovládal výběr rozložení. Nový proces načetl Editorial Workspace, Compact, Velké, 25 %, skryté Připravujeme a světlý motiv. Finální průchod včetně restartu trval 29 s.
- Fyzické DPI 100 %, zvýšené měřítko Domů 125 % přes ScaleOverride. Přesun mezi fyzickými monitory ani plná regrese neproběhly. Známé starší testy hlavičky Pathfinderu a velikosti monitoru nebyly potřeba. PF-01 zůstává v backlogu.
- Původní nastavení je čitelné. Nové volby jsou lokální v nepovinném poli cards. Starší Shell neznámé pole odmítá, před případným návratem je nutné použít výchozí volby karet, čímž se pole vynechá. Přenos těchto nových voleb v zálohách není součástí tohoto bloku.
- Lokálně spustit artifacts/current/RadimHub.Shell.exe. Skutečné snímky v artifacts/adx01/screens/ zahrnují classic.png, watermark.png, compact.png, dashboard.png, dock.png, editorial.png a settings.png. Git nepřenáší artifacts, na jiném počítači je nutné nové sestavení.

Další krok je Radimovo osobní vyzkoušení. Bez merge, vydání nebo zahájení dalších bloků.
