# Kalendář – etapa K-A (vylepšení 0.2.0)

## Stav předání

**Bloky 0–4 jsou hotové a Kalendář 0.2.0 je schválený (3. 12. 2026). Izolované sestavení je připravené. Sloučení do `main` a sestavení do `artifacts/current` čekají na koordinované vydání s XML Feed Explorerem.**

- **Dokončené požadavky:**
  - Blok 0: `docs/KALENDAR.md` uvádí sloučení do `main` (merge `ea5a121`), aktuální doporučený krok, skutečné umístění snímků a jmeniny jako RH-054. Kalendář 0.1.0 je vydaný s datem 2026-12-03 (`CHANGELOG.md`, roadmapa, přehled verzování). `docs/ROADMAP.md` má sekci Kalendář (RH-054 až RH-060, RH-062), RH-061 v Shellu, etapu K za etapou 0, 62 požadavků, další volné ID RH-063 a revizi 3. 12. 2026 s referenčním stavem `main` `81b0746`.
  - Blok 1 (RH-054): pevný seznam `Data/CzechNameDays.cs` (366 dnů, 368 jmen, viz [Rozhodnutí bloku 1](#rozhodnutí-bloku-1)). Záhlaví dne (`UI/DayRow.cs`) ukazuje pod datem svátek a pod ním jmeniny menším tlumeným písmem. Svátek je nově v barvě textu, a tedy výraznější. Tooltip dne v malém měsíci a texty pro čtečku jsou v `UI/DayInfo.cs`, malý měsíc hlásí den pod myší (`HoverDayChanged`). Řádek „Dnes má svátek …“ je v sidebaru nad malým měsícem (`WrapLabel` se zalomením do šířky sidebaru), mění se o půlnoci a v den bez jména se skryje. Přístupné názvy dne v týdnu a vybraného dne v malém měsíci obsahují svátek a „jmeniny …“.
  - Blok 2 (RH-055, RH-056): `CzechCalendar.IsWorkingDay` a `IsBridge` (viz [Rozhodnutí bloku 2](#rozhodnutí-bloku-2)). Den v týdnu má pod datem štítek „most“ v zaobleném rámečku, tooltip „Most – vhodný den na volno“ jen nad záhlavím dne a doplněný přístupný název. Malý měsíc má vlevo sloupec s ISO čísly týdnů (klik, Enter, šipky, tooltip „Týden N: rozsah“) a u mostu malý trojúhelník v pravém horním rohu buňky. Tooltip i přístupný název dne v malém měsíci uvádějí most.
  - Blok 3 (RH-057): tlačítko „Kopírovat týden jako text“ v záhlaví týdne mezi šipkou dalšího týdne a hledáním a zkratka Ctrl+Shift+C kopírují zobrazený týden jako prostý text (`UI/WeekText.cs`, viz [Rozhodnutí bloku 3](#rozhodnutí-bloku-3)). Před kopírováním se uloží rozepsaná poznámka. Potvrzení „Týden zkopírován.“ a chyba obsazené schránky se ukazují v pruhu zpráv. Text poznámek se nikam neloguje. Návod v `docs/KALENDAR.md` popisuje kopírování. Opravena dřívější chyba rozložení: po zmenšení okna za běhu zůstávalo záhlaví týdne vyšší (v `main` 126 místo 77 px, s novým tlačítkem 352 px), protože se výška měřila dřív, než se zúžilo hledání.
  - Blok 4 (RH-058): pole „od“ a „do“ přijímají kromě dosavadních formátů slova dnes, zítra, pozítří, názvy dnů a zkratky po–ne a +N (`DateText.TryParseWord`, viz [Rozhodnutí bloku 4](#rozhodnutí-bloku-4)). Po opuštění pole a před uložením se slovo nahradí celým datem (`KalendarWorkspace.ResolveDateWords`). Neplatný vstup i pravidla rozsahu se chovají jako dosud. Návod v `docs/KALENDAR.md` popisuje nové zápisy.
  - Úpravy po schválení (3. 12. 2026, viz [Schválené změny zadání](#schválené-změny-zadání-3-12-2026)): „dnes“, „zítra“ a „pozítří“ se počítají od skutečného dneška z `TimeProvider` v obou polích, názvy dnů a +N od dosavadního výchozího bodu. +N i dosavadní číselný formát data přijímají jen číslice 0–9 a čtou se přes `TryParse`, resp. `NumberStyles.None`. Dřív `\d` propustilo i jiné Unicode číslice (například plnošířkové) a `int.Parse` pak vyhodilo výjimku při ukládání. Zápis do schránky při zavírání modulu jde přes stejné nahraditelné `SetClipboard` jako kopírování týdne. UI testy ve výchozím stavu schránku jen zachytí (`Host.Clipboarded`) a skutečnou schránku Windows použijí jen dva testy s přepínačem `--clipboard`. Testovací program má filtr `--only "část názvu|další"`.
  - Vydání: `<Version>` Kalendáře 0.2.0, záznam v `CHANGELOG.md`, `docs/MODULE_VERSIONING.md` a `docs/ROADMAP.md` (RH-054 až RH-058 hotové na větvi). Shell zůstává 0.4.0.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:** koordinované společné vydání s XML Feed Explorerem: sloučení do `main` a sestavení do `artifacts/current`, obojí jen po schválení. Potom odstranit worktree a výstupy etapy.
- **Testy (3. 12. 2026, nově naměřené):**
  - Blok 0 mění jen dokumentaci, testy se nespouštěly.
  - Blok 1, data (`RadimHub.Kalendar.Tests.exe`): 26 úspěšných, 0 neúspěšných, z toho 5 nových. Nové testy pokrývají všech 366 dnů v běžném i přestupném roce, 29. 2. jen v přestupném roce (Lumír a Bedřich se neposouvají), přesně 9 dnů bez jména, svátky se jmény (28. 9., 17. 11., 24. a 26. 12.), dny se dvěma jmény a jejich spojení, kontrolu 23 dnů napříč měsíci a čistotu jmen.
  - Blok 1, UI (`--ui`): 26 úspěšných, 0 neúspěšných, z toho 4 nové. Ověřují záhlaví se svátkem i jmeninami (28. 9.), svátek bez jména (25. 12.), dlouhé texty v minimálním okně (5. 7., 10. 7., 27. 10.) bez ořezu, tooltip malého měsíce včetně zrušení po odchodu myši, přístupný název vybraného dne a řádek v sidebaru přes dvě půlnoci (24. → 25. → 26. 12.) i po změně týdne. Celá UI sada Kalendáře běžela, protože blok mění rozložení řádku dne, které používají všechny UI testy. Dva čisté běhy po sobě, třetí běh se snímky: 28 úspěšných.
  - Při prvních dvou bězích selhaly střídavě různé testy s „No focused control“, které změna nezasahuje (zápis Enter/Esc, úprava, 5 000 poznámek). Testovací okno přišlo o fokus, protože se během běhu pracovalo v jiném okně. Následné dva běhy prošly bez chyby. Jediné opakované selhání bylo v novém testu tooltipu (syntetický pohyb myši ihned zrušil skutečný WM_MOUSELEAVE) a je opravené.
  - Blok 2, data: 28 úspěšných, 0 neúspěšných, z toho 2 nové. Přesný seznam mostů 2024–2030 (16 dnů) se porovnává se seznamem spočítaným nezávisle mimo implementaci. Pokrytí: Velikonoce (žádný most ±7 dní), 1. a 8. 5. (2025, 2029), 5.–6. 7. (2027 bez mostu, 2028 most 7. 7.), 28. 9., 28. 10., 17. 11. a Vánoce (2024, 2030), přelom roku (2. 1. 2026, 31. 12. 2029) a definice pro každý den 2024–2030.
  - Blok 2, UI: 30 úspěšných, 0 neúspěšných, z toho 4 nové. Pokrývají štítek, tooltip jen nad záhlavím a přístupný název mostu, i když je most dnešek. Dále geometrii značky v malém měsíci proti kroužku dneška, tečce poznámky a pruhu týdne (i se svislým posuvníkem sidebaru), čísla týdnů (klik, šipky, Enter, týden 53 přes přelom roku, leden 2027 začíná týdnem 53) a šířku sloupce týdnů i buněk v nejužším sidebaru. Dva čisté běhy. Při běhu se snímky (32 úspěšných, 1 neúspěšný) jednou selhal starší test zavření se zkopírováním do schránky, jehož kód se nezměnil. Schránka je sdílená se systémem a v dalším běhu test prošel (30/30).
  - Blok 3, data: 31 úspěšných, 0 neúspěšných, z toho 3 nové. Ověřují přesný text týdne 49 (dvě poznámky ve středě oddělené „; “, vícedenní Volno s rozsahem u každého dne, poznámka mimo týden se nevkládá), týdne 52 (svátky 24.–26. 12. s poznámkou i bez ní, bez jmenin), týdne 47 (svátek 17. 11. bez mostu 16. 11.), prázdného týdne (jen nadpis) a týdne 53 přes přelom roku 2026/2027 včetně Nového roku. Řádky končí CRLF.
  - Blok 3, UI: 36 úspěšných, 0 neúspěšných, z toho 6 nových. Pokrývají tlačítko (přístupný název, tooltip se zkratkou, umístění v záhlaví, kopírování zobrazeného týdne i po přechodu na týden 52), zkratku Ctrl+Shift+C ze dne i z editoru (rozepsaný text se uloží a je v textu, Ctrl+C bez Shift týden nekopíruje, při chybě uložení se nic nezkopíruje a text zůstane v editoru), obsazenou schránku (chybová zpráva), skutečnou schránku Windows s obnovením původního obsahu, rozložení záhlaví v minimálním okně a výšku záhlaví po zmenšení okna za běhu. Nový test výšky bez opravy selže (352 místo 77 px). Zkratka se v testu volá přes `ProcessCmdKey`, protože syntetická zpráva WM_KEYDOWN nenese stav Ctrl a Shift. Celá UI sada běžela, protože se změnilo rozložení záhlaví, které používají všechny UI testy. Čistý běh 36/36. Další dva běhy (35/36 a se snímky 39/40) měly vždy jedno selhání v jiném starším testu, jehož kód se nezměnil: „No focused control“ u 5 000 poznámek (okno ztratilo fokus při práci v jiném okně) a obsazená sdílená schránka u testu zavření. Testy bloku 3 prošly ve všech bězích.
  - Konzumenti: `tests/RadimHub.Tests` se Shellem se sestavil bez chyb a varování. Kontrakty se nezměnily, jejich testy se nespouštěly.
  - Blok 4, data: 35 úspěšných, 0 neúspěšných, z toho 4 nové. Ověřují dnes, zítra, pozítří a +N (+0 až +9999) ve všech variantách velikosti písmen a diakritiky, všechny názvy dnů a zkratky, všech 49 kombinací výchozího a cílového dne (1 až 7 dní dopředu, nikdy tentýž den), přelom týdne (z neděle), měsíce (30. 11., 31. 1., 28. 2. v běžném i přestupném roce) a roku (31. 12. 2026 → pátek 1. 1., pondělí 4. 1. 2027; +366 přes přestupný rok), konec rozsahu `DateOnly`, odmítnutí neplatných slov a nezměněné číselné formáty.
  - Blok 4, UI: 40 úspěšných, 0 neúspěšných, z toho 4 nové. Pokrývají nahrazení slova po opuštění pole i při uložení Enterem z pole, „dnes“ v „do“ jako jednodenní poznámku, úpravu („od“ od upravovaného dne, ne od původního začátku, „do“ od nového začátku, obě slova najednou), přelom roku (31. 12. 2026 + „po“ = 4. 1. 2027, poznámka v týdnu 1), týdne a měsíce, neplatné slovo (tiše zůstane, při uložení stejná chyba jako dřív), limit 366 dní (+366 odmítnuto s datem v poli, +365 uloženo), konec před začátkem a neplatné „od“ se slovem v „do“. Celá UI sada běžela, protože se změnilo ukládání (`TryCommit`), které používá většina UI testů. Dva čisté běhy po sobě (40/40). V prvním běhu jednou selhal starší test chyby uložení („Week change after recovery must save“). V jeho průchodu je pole „do“ prázdné a „od“ skryté, takže nová logika nic nemění, a stejný test selhal už v bloku 3 před změnou. Šlo o ztrátu fokusu. V běhu se snímky (44/45) selhal starší test poškozeného souboru na čase zavření, stejně jako v bloku 3 před změnou.
  - Konzumenti bloku 4: `tests/RadimHub.Tests` se Shellem se sestavil bez chyb a varování.
  - Úpravy po schválení, cílené testy podle pokynu uživatele: data 37 úspěšných, 0 neúspěšných, z toho 2 nové (slova vůči dnešku a jinému výchozímu bodu včetně přelomu roku a konce rozsahu, odmítnutí jiných Unicode číslic bez výjimky v +N i v číselném formátu). UI `--only` (data slovy, zavírání a schránka, kopírování týdne, poškozený soubor, chyba uložení, úprava, pole editoru, vícedenní poznámky): dva běhy 15/15, z toho 1 nový test (zítra a pozítří po půlnoci na přelomu roku, zítra před začátkem poznámky). S `--clipboard` jednou 3/3 (oba testy skutečné schránky, v tom běhu se schránka uživatele přepsala a obnovil se jen text). `tests/RadimHub.Tests` se sestavil a test verzí prošel (5/5). Celá UI sada se nespouštěla, nezměněné cesty pokryly běhy bloku 4.
- **Známé nestabilní testy (evidence):** UI testy posílají klávesy prvku s fokusem a pracují ve skutečném okně. Když se během běhu pracuje v jiném okně, střídavě selhávají testy, jejichž kód se nezměnil. Zaznamenaná selhání 3. 12. 2026: „No focused control“ (zápis Enter/Esc, úprava, 5 000 poznámek, hledání), „Values differ 2026-W48/W49“ (klávesnice), „Week change after recovery must save“ (chyba uložení), „Shutdown did not finish“ (poškozený soubor) a obsazená schránka u testu zavření (před zavedením zachycení schránky). Opakované běhy bez práce na počítači procházejí. Doporučení: UI testy spouštět bez současné práce, selhání v nezměněném kódu nejdřív zopakovat.
- **Vizuální kontrola:** snímky při 96 DPI v obou motivech jsou zkontrolované. Jsou v `artifacts/kalendar-ka/ka-block1` (týden 27 se svátky 5. 7. a jmény, týden 40 se Dnem české státnosti a Václavem, minimální okno) a v `artifacts/kalendar-ka/block2` a `block3` (regrese dřívějších snímků s jmeninami). Svátek je výraznější než jmeniny, dlouhý název svátku se zalomí bez ořezu a nekoliduje se zvýrazněním dneška ani s editorem. Víkendové řádky s jmeninami jsou o řádek vyšší než dřív, ale pořád nižší než všední dny. V minimálním okně se sidebar posouvá stejně jako dřív. Vyšší DPI ověří uživatel v reálném okně. Blok 2: `artifacts/kalendar-ka/ka-block2` (týden 47 s dneškem 16. 11. 2026, který je zároveň mostem, fokus na čísle týdne a minimální okno s mosty 2. a 9. 5. 2025). Štítek „most“ je čitelný a nekoliduje se zvýrazněním dneška, roh mostu v malém měsíci nepřekrývá kroužek dneška, tečku ani pruh týdne. Buňky malého měsíce jsou kvůli sloupci týdnů užší (asi 26 místo 29 px při 96 DPI), čísla dnů a kroužek dneška se vejdou i se svislým posuvníkem. Rozměry jsou v logických jednotkách, při vyšším DPI se mění poměrně. Blok 3: `artifacts/kalendar-ka/ka-block3` (týden 49 po zkopírování s fokusem na tlačítku a minimální okno v obou motivech). Ikona kopírování má stejnou velikost a styl jako šipky, fokus je zřetelný a potvrzení je v pruhu zpráv. V minimálním okně se hledání zúží, nic se nepřekrývá a záhlaví po zmenšení okna zůstává stejně vysoké (dříve vysoké snímky `block2/narrow-edit`, `block3/narrow` a `final/long-edit-narrow` mají opět 77 px). Blok 4: `artifacts/kalendar-ka/ka-block4` (úprava vícedenní poznámky z pátku 4. 12., kde „zítra“ v „od“ je 5. 12. 2026 a „pá“ v „do“ je 11. 12. 2026, v plném i minimálním okně a v obou motivech). Celé datum s rokem se do polí vejde i v zalomeném editoru.
- **Známá omezení a neověřené oblasti:** ověření Kalendáře 0.1.0 při 125–200 % v reálném okně provede uživatel. Testovací snímky se dřív pořizovaly kopií obrazovky, a když testovací okno překrylo jiné okno, zachytily jeho obsah. Pomocná funkce `Capture` teď používá `PrintWindow` a vykresluje jen testovací okno. Snímky z běhu, kdy bylo okno překryté, byly smazány a v gitu nikdy nebyly. UI testy s fokusem a schránkou jsou citlivé na současnou práci v jiném okně, proto je spouštějte bez práce na počítači. Tooltip malého měsíce ověřuje UI test programově (text a jeho zrušení), samotné bublinové okno se na snímku nezachycuje.
- **Pracovní kopie:** se souhlasem uživatele (3. 12. 2026) se pracuje v dočasném worktree `artifacts/worktrees/kalendar-0.2`, protože hlavní pracovní kopie obsahuje neuložené změny jiné etapy na větvi `feature/xml-feed-explorer-workflow-refinement`. Worktree se po etapě odstraní. Na jiném počítači stačí běžný checkout větve.
- **Souhlas s commitem a pushem:** udělen 3. 12. 2026 pro průběžné commity a push na větvi `feature/kalendar-0.2`, nikoli pro `main`.
- **Výchozí větev:** `feature/kalendar-0.2`, založená z `main` `81b0746` (Merge roadmap 2.0).
- **Sestavení:** izolované sestavení Release win-x64 (framework-dependent, bez pdb, 224 souborů) je v `artifacts/kalendar-ka/release-0.2.0`: Kalendář 0.2.0, Shell 0.4.0 a XML Feed Explorer 0.4.0 ve stavu `main`. `artifacts/current` se nepřepisuje, obsahuje novější XML Feed Explorer z větve `feature/xml-feed-explorer-workflow-refinement`. Příkaz z kořene worktree: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path ../../kalendar-ka/publish-build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o ../../kalendar-ka/release-0.2.0`. Git obsah `artifacts/` nepřenáší, na jiném počítači je potřeba nové sestavení.
- **Doporučený další krok:** po dokončení XML Feed Exploreru koordinované vydání. Sloučení obou větví do `main` a jedno sestavení do `artifacts/current` až po schválení a po záloze dat XML Feed Exploreru. Worktree `artifacts/worktrees/kalendar-0.2` a výstupy `artifacts/kalendar-ka` zůstávají do společné integrace.

### Rozhodnutí bloku 1

- **Zdroj a ověření seznamu (3. 12. 2026):** základem je text kalendáře pro rok 2000 ze stránky „Den v kalendáři“ na kalendar.beda.cz. Ta pro každý den ukazuje, jak se text tištěných kalendářů měnil v letech. Rok 2000 odpovídá klasickému občanskému kalendáři z 90. let, z něhož vychází většina dnešních vydavatelů (podle článku Wikipedie „Jmeniny v Česku“). Pozdější doplňky (například Alfréd 28. 10., Tobiáš 2. 11., Ambrož 7. 12.) se nepřebírají. Seznam je strojově porovnaný se dvěma dalšími zdroji:
  - API nameday.abalin.net (země `cz`): jména se shodují ve 363 dnech. Liší se překlep „Magdeléna“ (22. 7.), chybějící Oliver (2. 10.) a Ambrož navíc (7. 12.). Názvy svátků, které API vkládá mezi jména, se neporovnávají.
  - Wikipedie „Jmeniny v Česku“ (revize 26416410): ve 344 dnech obsahuje všechna jména seznamu. Ve zbylých se liší pravopisem (Stella, Marian, Vincent, Magdalena, Justina, Theodor, Cecilie, Emilie, Lydie) nebo pozdějšími či přidanými jmény. Pravopis seznamu potvrzují oba ostatní zdroje.
- **Dny bez jména (9):** 1. 1., 6. 1. (Tři králové nejsou křestní jméno), 1. 5., 8. 5., 5. 7., 6. 7., 28. 10., 2. 11. (Památka zesnulých) a 25. 12. Kalendář v nich uvádí jen název svátku nebo památného dne, žádné jméno se nedoplňuje. **5. 7.** je den Cyrila a Metoděje, ale kalendář ho uvádí jen jako státní svátek, ne jako jmeniny. Oba primární zdroje se shodují, Wikipedie jména uvádí. Pokud chce uživatel na 5. 7. zobrazovat „Cyril a Metoděj“, jde o změnu jednoho řádku tabulky a testu.
- **Svátky se jmény:** 28. 9. Václav, 17. 11. Mahulena, 24. 12. Adam a Eva, 26. 12. Štěpán. Popisky jako Hromnice (2. 2.) nebo Květnové povstání (5. 5.) nejsou jména a v seznamu nejsou.
- **Více jmen (11 dnů):** 14. 3. Rút a Matylda, 16. 3. Elena a Herbert, 7. 4. Heřman a Hermína, 7. 6. Iveta a Slavoj, 29. 6. Petr a Pavel, 10. 7. Libuše a Amálie, 1. 9. Linda a Samuel, 2. 10. Olívie a Oliver, 9. 10. Štefan a Sára, 27. 10. Šarlota a Zoe, 24. 12. Adam a Eva. Zobrazují se spojené „a“.
- **29. 2.:** Horymír, jen v přestupném roce. V ostatních letech se nezobrazuje a jména 28. 2. a 1. 3. se neposouvají.
- **Zobrazení:** v záhlaví dne je pod datem nejdřív svátek (barva `Text`) a pod ním jmeniny (`Muted`, menší písmo). Úzké záhlaví (128–168 px) nedovolí oba texty vedle sebe na jednom řádku, proto jsou pod sebou. Tooltip dne v malém měsíci obsahuje datum, svátek, „Jmeniny: …“ a „Má poznámky“. Řádek „Dnes má svátek …“ je v sidebaru nad malým měsícem. Hledání podle jména není součástí etapy (RH-017).

### Rozhodnutí bloku 2

- **Most** je pracovní den (pondělí až pátek, který není dnem pracovního klidu) s nepracovním dnem z obou stran. Jen jednodenní mosty. Svátky sousedního roku se počítají, například 2. 1. 2026 po Novém roce ve čtvrtek nebo 31. 12. 2029 před Novým rokem v úterý.
- **Týden:** štítek „most“ (tlumený text v zaobleném rámečku) pod datem v místě, kde jiný den má svátek. Most nikdy není svátek, takže se nepřekrývají. Tooltip „Most – vhodný den na volno“ se ukazuje jen nad záhlavím dne, ne nad poznámkami. Přístupný název: „…, most – vhodný den na volno, jmeniny …“.
- **Malý měsíc:** trojúhelník 5 logických px v pravém horním rohu buňky v tlumené barvě, tedy tvar a ne jen barva. Leží mimo kroužek dneška (test měří vzdálenost), mimo tečku poznámky dole a začíná nad pruhem zobrazeného týdne.
- **Čísla týdnů:** sloupec 22 logických px vlevo, ISO 8601. Číslo zobrazeného týdne je v barvě textu, ostatní tlumená. Klik nebo Enter otevře týden. Malý měsíc se po výběru týdne řídí jeho čtvrtkem, aby první a poslední řádek nepřepnul měsíc. Klávesnice: šipka vlevo z pondělí vybere číslo týdne, šipka vpravo se vrátí na pondělí, šipky nahoru a dolů přecházejí mezi týdny. **Změna chování:** šipka vlevo z pondělí dřív přešla na předchozí neděli, teď vybere číslo týdne.

### Rozhodnutí bloku 3

- **Ovládání:** tlačítko s ikonou kopírování (Segoe MDL2 E8C8) v záhlaví týdne mezi šipkou dalšího týdne a hledáním, v pořadí tabulátoru za šipkou. Tooltip „Kopírovat týden jako text (Ctrl+Shift+C)“, přístupný název „Kopírovat týden jako text“. Zkratka Ctrl+Shift+C funguje v celém modulu včetně editoru poznámky. Ctrl+C dál kopíruje označený text.
- **Co se kopíruje:** vždy zobrazený týden, ne dnešní. Rozepsaná poznámka se nejdřív uloží. Pokud uložení selže, nic se nezkopíruje a text zůstane v editoru.
- **Formát:** první řádek „Týden 49 (30. 11. – 6. 12. 2026)“, pak jen dny s poznámkou nebo svátkem: „Po 30. 11.: Volno – text; Jiné – text“. Svátek je v závorce za datem dne („Čt 24. 12. (Štědrý den): Volno – …“), den jen se svátkem nemá dvojtečku („Pá 25. 12. (1. svátek vánoční)“). Poznámky jsou ve stejném pořadí jako v týdnu. Vícedenní poznámka má u každého dne rozsah v závorce, rok jen u rozsahu přes přelom roku. Jmeniny ani mosty se nevkládají. Týden bez poznámek a svátků obsahuje jen nadpis. Řádky končí CRLF.
- **Chyby:** obsazená schránka zobrazí v pruhu zpráv chybu „Schránka je právě obsazená jinou aplikací. Zkuste kopírování znovu.“ a nic dalšího se neděje. Text poznámek se do zpráv ani logů nedostává.

### Rozhodnutí bloku 4

- **Slova:** dnes, zítra, pozítří, pondělí–neděle, zkratky po, út, st, čt, pá, so, ne a +N (nejvýše čtyři číslice, mezera za + je povolená). Velikost písmen, diakritika a okolní mezery nerozhodují. Jiné tvary (zítřek, „po.“, „příští pátek“, záporné posuny, slova s datem) se nepřijímají.
- **Dnešek:** „dnes“, „zítra“ a „pozítří“ mají v obou polích přirozený význam vůči skutečnému dnešku (`TimeProvider` modulu, po půlnoci se posunou). Výsledek před začátkem poznámky odmítne dosavadní pravidlo konce před začátkem.
- **Výchozí bod** pro názvy dnů a +N: pro „od“ den, do kterého se zapisuje (u úpravy den, na kterém byla poznámka otevřena), pro „do“ začátek poznámky (u nového zápisu tento den, u úpravy přečtené „od“). Název dne je nejbližší takový den po výchozím bodu, nikdy tentýž den (ze středy je „st“ za týden).
- **Číslice:** +N i číselný formát data přijímají jen číslice 0–9. Jiné Unicode číslice se nepřečtou a chovají se jako neplatný vstup.
- **Nahrazení:** po opuštění pole a na začátku uložení se slovo přepíše na celé datum s rokem („4. 12. 2026“), aby bylo vidět, co se uloží, i když uložení selže (například přes 366 dní). Když je „od“ neplatné, slovo v „do“ nemá výchozí bod, zůstane a chyba se hlásí u „od“ jako dosud.
- **Nezměněno:** číselné formáty, chybové zprávy, limit 366 dní a kontrola konce před začátkem.

## Zadání

Platí [AGENTS.md](../AGENTS.md), [designový standard modulů](MODULE_DESIGN_GUIDELINES.md) a pravidla soukromí z [KALENDAR.md](KALENDAR.md#soukromí). Požadavky jsou v [roadmapě](ROADMAP.md#kalendář).

- **Etapa:** K-A, cílová verze Kalendáře 0.2.0.
- **Větev:** `feature/kalendar-0.2` z aktuálního `main`. Souhlas s průběžnými commity a pushem na této větvi, ne do `main`.

### Omezení celé etapy

- Neměnit schéma `calendar.json` ani soubory `Data/CalendarStore.cs` a `Data/CalendarDocument.cs`. Paralelně je mění větev `feature/settings-profiles-backup`.
- Neměnit Contracts, Controls ani Shell kromě sestavení a verze při vydání.
- Nepřidávat balíčky. Vše funguje bez internetu.
- Každý blok ukončit cílenými testy, vizuální kontrolou v obou motivech, commitem, pushem a aktualizací Stavu předání.

### Blok 0 – dokumentace a vydání 0.1.0 (bez kódu)

- `docs/KALENDAR.md`, Stav předání: modul je sloučený do `main` (merge `ea5a121`). Opravit zastaralý „Doporučený další krok“ a větu o přiložení snímků. Ověření 125–200 % zůstává jako zbývající, provede ho uživatel.
- Uživatel schválil vydání Kalendáře 0.1.0: doplnit datum do `CHANGELOG.md` a upravit dokumenty, které vydání zmiňují.
- `docs/ROADMAP.md`: sekce Kalendář s požadavky RH-054 Jmeniny, RH-055 Mosty, RH-056 Čísla týdnů v malém měsíci, RH-057 Kopírování týdne jako text, RH-058 Zadávání dat slovy (etapa K-A), RH-059 Přesun a duplikace přes nabídku, RH-060 Vrácení úpravy (etapa K-B), RH-062 Přetažení myší a našeptávání (Odloženo). Do Shellu RH-061 volitelný kontrakt živého obsahu karet modulů (etapa 3, S-A). Etapu Kalendáře zařadit za etapu 0. Další volné ID RH-063, upravit počet požadavků, revizi a referenční stav `main`.
- `docs/KALENDAR.md`, Mimo rozsah: jmeniny jsou nově RH-054.

### Blok 1 – jmeniny (RH-054)

- Seznam podle českého občanského kalendáře jako pevná data v kódu. Ve Stavu předání uvést zdroj, se kterým byl seznam ověřen.
- Zvláštní dny (státní svátek místo jména, více jmen, 29. 2.) zjistit, zdokumentovat a otestovat. Nevymýšlet jména tam, kde žádné není.
- Zobrazení: v záhlaví dne pod datem, vedle případného názvu svátku, menším písmem (svátek má přednost a zůstane výraznější); v tooltipu dne v malém měsíci; v sidebaru řádek „Dnes má svátek …“, který se změní o půlnoci. Doplnit názvy pro čtečku obrazovky.
- Ověřit den se svátkem i jmeninami, dlouhá jména a minimální okno.

### Blok 2 – mosty a čísla týdnů (RH-055, RH-056)

- Most = pracovní den (po–pá, ne svátek), který má z obou stran nepracovní den (víkend nebo svátek). Jen jednodenní mosty.
- Označit ho jemně v týdnu i v malém měsíci, nezávisle na barvě (tvar nebo popisek), s tooltipem „Most – vhodný den na volno“ a v názvu pro čtečku. Nesmí kolidovat se zvýrazněním dneška, tečkami poznámek ani pruhem zobrazeného týdne.
- Malý měsíc: úzký sloupec s ISO čísly týdnů vlevo, klik nebo Enter otevře týden. Ověřit minimální šířku okna a DPI.
- Testy: mosty kolem Velikonoc, 1. a 8. 5., 5.–6. 7., 28. 9., 28. 10., 17. 11. a Vánoc v letech 2025–2028; přelom roku.

### Blok 3 – kopírování týdne (RH-057)

- Tlačítko nebo položka v záhlaví týdne a zkratka Ctrl+Shift+C.
- Prostý text: první řádek „Týden 49 (30. 11. – 6. 12. 2026)“, pak jen dny s poznámkou nebo svátkem ve tvaru „Po 30. 11.: Volno – text“; více poznámek oddělit „; “. Vícedenní poznámka u každého dne s rozsahem v závorce. Svátek uvést u dne. Jmeniny nevkládat.
- Potvrzení „Týden zkopírován“ v pruhu zpráv. Text poznámek nelogovat.

### Blok 4 – zadávání dat slovy (RH-058)

- V polích „od“ a „do“ kromě dnešních formátů přijmout: dnes, zítra, pozítří, názvy dní (pondělí–neděle, zkratky po–ne, s diakritikou i bez, libovolná velikost písmen) a +N (počet dní).
- Výchozí bod: pro „do“ datum začátku poznámky, pro „od“ den, do kterého se zapisuje. „zítra“ = výchozí bod + 1, název dne = nejbližší takový den po výchozím bodu (ne tentýž den), +N = výchozí bod + N.
- Po opuštění pole nebo uložení se slovo nahradí skutečným datem, aby bylo vidět, co se uložilo. Neplatný vstup se chová jako dosud.
- Pravidla rozsahu (nejvýše 366 dní, konec ne před začátkem) platí beze změny. Otestovat přelom týdne, měsíce a roku.

### Vydání

- Po dokončení bloků navrhnout verzi Kalendáře 0.2.0 a posoudit dopad na verzi Shellu podle [MODULE_VERSIONING.md](MODULE_VERSIONING.md). Zvýšit je až po schválení uživatelem.
- Připravit build do `artifacts/current`. Pokud obsahuje novější XML Feed Explorer, předem upozornit uživatele na zálohu jeho dat.
- Neslučovat do `main` bez schválení.
- Report na konci každého bloku: co je hotové, testy a výsledky, vizuální kontrola, commit a co čeká na rozhodnutí uživatele.

### Schválené změny zadání (3. 12. 2026)

- Kalendář se zvyšuje na 0.2.0, Shell zůstává 0.4.0. Aktualizovat `CHANGELOG.md` a přehled verzí.
- Připravit izolované sestavení Kalendáře. `artifacts/current` zatím nepřepisovat, čeká se na dokončení XML Feed Exploreru a koordinované společné vydání.
- Test se skutečnou schránkou Windows jen na výslovný přepínač. Běžné automatické testy nesmí zasahovat do uživatelovy schránky.
- „dnes“, „zítra“ a „pozítří“ mají v obou polích přirozený význam vůči skutečnému dnešku (existující `TimeProvider`). +N a názvy dnů zůstávají vůči dosavadnímu výchozímu bodu.
- Parser +N ošetří nestandardní Unicode číslice pomocí `[0-9]` a `TryParse`.
- Po úpravách stačí cílené testy. Známou nestabilitu testů závislých na fokusu evidovat.
- Commit a push do `feature/kalendar-0.2`. `main` ani `artifacts/current` neměnit. Worktree a testovací výstupy ponechat do společné integrace.
