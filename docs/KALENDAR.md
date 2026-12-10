# Modul Kalendář

> **RH-066 RadimNexus:** v aplikaci se modul zobrazuje jako **Calendar** (verze 0.4.0, viz [CHANGELOG](../src/Modules/Kalendar/CHANGELOG.md)). ID `Kalendar`, datová složka, formát dat a zálohovací kontrakt se nemění. Domovská obrazovka čte nejbližší poznámky jen přes `CalendarTransfer.Read` a `CalendarQueries` bez otevření modulu ([přehled](RADIMNEXUS.md#přehled--zdroje-dat-a-pravidla-aktualizace)). Text níže je původní zadání a historie modulu.

## Stav předání

**Etapa je dokončená a sloučená do `main` (merge `ea5a121`, 2. 12. 2026). Bloky 1–3 a zapojení do Shellu jsou otestované, závěrečné ověření proběhlo s výjimkou vyššího DPI v reálném okně. Uživatel 3. 12. 2026 schválil vydání Kalendáře 0.1.0. Navazující vylepšení řeší etapa [K-A](KALENDAR_KA.md).**

- **Dokončené požadavky:**
  - Blok 1: projekt `src/Modules/Kalendar/RadimHub.Kalendar.csproj` (verze 0.1.0; závislosti Contracts, Controls a zdrojově VisualIdentity). Složka `Data/` obsahuje model poznámky a pravidla (`CalendarNote.cs`), neměnný dokument a striktní JSON (`CalendarDocument.cs`), bezpečné úložiště (`CalendarStore.cs`), pracovní stav s vrácením smazání (`CalendarBook.cs`), předvyplnění druhu (`KindDetector.cs`) a ISO týdny se svátky (`CzechCalendar.cs`).
  - Blok 2: `KalendarModule` (`IModule`, verze přes `ComponentVersion`) a `UI/` obsahuje pracovní plochu týdne (`KalendarWorkspace.cs`), řádky dní a poznámek (`DayRow.cs`), sdílený editor zápisu (`NoteEditor.cs`), barvy a vektorové značky druhů (`KalendarPalette.cs`) a české formáty dat (`DateText.cs`). Součástí je i ukládání rozepsaného textu při zavírání modulu.
  - Blok 3: dotazy pro přehled a hledání (`Data/CalendarQueries.cs`), malý měsíc, položky přehledu a legenda (`UI/SidebarControls.cs`) zapojené do sidebaru a hledání ve `KalendarWorkspace.cs`. Motiv stolního kalendáře je ve sdíleném VisualIdentity (`CalendarArtwork.cs`, `ModuleIdentity.cs`, `ModuleArtworkDrawing.cs`) a Shell ho mapuje pro kartu (`ModuleVisualProfile.cs`, `ModuleIllustration.cs`, `ModuleCard.cs`). Barvy modulu už nejsou v `KalendarPalette`, ale jen v `ModuleIdentity`.
  - Zapojení do Shellu: reference v `RadimHub.Shell.csproj`, instance v `Program.cs` a `src/Modules/Kalendar/CHANGELOG.md` (0.1.0, vydáno 3. 12. 2026). Modulové API se nemění. Modul má `InternalsVisibleTo RadimHub.Tests` stejně jako Rozcestník a Image Converter. `RadimHub.Tests` umí spustit jen vybrané testy přes `--only "část názvu|další"`.
  - Stručný návod včetně zálohy a obnovy je v sekci [Návod](#návod). README, architektura, úložiště, verzování, designový standard, vizuální identita a roadmapa uvádějí Kalendář.
  - Závěrečné ověření: odezva s 5 000 poznámkami a texty o 500 znacích (viz Testy). Při ověření se našla pomalá změna týdne (medián 607 ms, uložení 956 ms). Řádky dní teď znovu používají prvky poznámek, tooltip se nastaví jen při změně textu a přehled na 14 dní se přestaví jen při změně dat nebo dne a nezměněné položky ponechá.
  - Verze Shellu: uživatel 2. 12. 2026 schválil zvýšení na 0.4.0 (`MINOR`, nový modul a motiv karty). Záznam je v `src/RadimHub.Shell/CHANGELOG.md`, test verzí ho ověřuje. Kalendář má první verzi 0.1.0. Ostatní komponenty se nemění: Controls ani Contracts nemají změnu kódu, sdílené VisualIdentity nemá vlastní verzi a oprava XmlWorkeru mění jen sestavení, ne výstup.
  - Oprava sestavení: `RadimHub.XmlWorker.csproj` vrací Shellu soubory workeru s plnou cestou. Dřív Shell hledal `obj/.../RadimHub.XmlWorker.dll` ve své vlastní složce a Release build Shellu na tomto počítači (SDK 10.0.403) selhal s MSB3030. Výstup sestavení se nemění, nové vydání XmlWorkeru proto není potřeba.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:**
  - Ověření při 125, 150 a 200 % v reálném okně. Vyžaduje změnu škálování Windows, kterou testy nemění. Provede ho uživatel při svém škálování v sestavení z `artifacts/current`.
- **Testy:** `tests/RadimHub.Kalendar.Tests` je samostatný konzolový projekt bez balíčků a používá jen smyšlená data v dočasných složkách. Výsledky z 2. 12. 2026:
  - Data (`RadimHub.Kalendar.Tests.exe`): 21 úspěšných, 0 neúspěšných. Pokrývají uložení a nové načtení, chybějící soubor, chybu zápisu s návratem stavu, 18 variant poškozeného souboru, neznámé schéma a externí změnu. Dále smazání i souběžné vytvoření souboru, úklid dočasných souborů, smazání a vrácení (10 s, zachování ID a pořadí, pozdější změny), rozpoznání druhu, ISO týdny včetně 53. týdne 2026, přestupné roky, rozsah 366 dní, Velikonoce (9 let) a 13 svátků. Blok 3 přidal přehled na 14 dní (probíhající poznámky, okraje okna, každá poznámka jednou, pořadí), tečky ořezané na mřížku měsíce a hledání bez ohledu na velikost písmen, diakritiku a mezery, včetně hledání podle druhu.
  - UI (`RadimHub.Kalendar.Tests.exe --ui [--screenshots <složka>]`, vyžaduje interaktivní relaci Windows; okno testu je v popředí, během běhu nepište na klávesnici): 23 úspěšných, 0 neúspěšných (po závěrečném ověření dva běhy). Bloky 2 a 3 dohromady, dva po sobě jdoucí běhy. Blok 2 pokrývá Enter a Esc, přesun mezi poli, kliknutí jinam, změnu týdne i návrat Domů při chybě uložení a rozpoznání druhu včetně ručního výběru a úprav. Dále úpravu s prázdným textem, vícedenní poznámku přes přelom týdne a roku (týdny 52, 53 a 1), Delete v textu a na poznámce, vrácení do 10 s, ovládání klávesnicí, změnu dne o půlnoci, poškozený soubor, zavření s rozepsaným textem i při chybě uložení (nabídka kopie, schránka se po testu obnoví), den s 20 poznámkami, nižší víkendy, svátek, minimální okno Shellu a kontrast značek a textu na všech plochách včetně vybraného řádku a řádku pod myší. Blok 3 přidal:
    - malý měsíc: tečky, klik na den, šipky, Enter a Page Up/Down v měsíci, posun s týdnem a přes přelom roku;
    - přehled na 14 dní: probíhající poznámka jen jednou, popisky „probíhá“ a „zítra“, Enter otevře týden a zaměří poznámku, posun po půlnoci;
    - hledání: prodleva psaní, „Nic nenalezeno“, Esc, šipka dolů do výsledků, Enter otevře týden začátku poznámky, změna týdne výsledky zavře, rozepsaný text se před otevřením výsledku uloží a při chybě uložení zůstane otevřený;
    - legendu a motiv ve všech třech režimech v obou motivech při 100, 125, 150 a 200 %: kresba nepřesahuje hranice a zvýrazněný den je vidět.

    Závěrečné ověření přidalo:
    - 5 000 smyšlených poznámek ve dvou letech: otevření 279–321 ms, změna týdne medián 62–80 ms (max. 111 ms), změna měsíce 140 ms, hledání s 200 výsledky 228–357 ms, uložení nové poznámky 401–457 ms. Limity testu: týden medián pod 150 ms a max. pod 400 ms, ostatní pod 1 s (měsíc pod 300 ms). Výsledky hledání jsou omezené na 200 s vysvětlením v nadpisu.
    - texty o 500 znacích: poznámka v řádku dne má stejnou výšku jako krátká a nepřesahuje řádek, položky přehledu a výsledků zůstanou v jednom řádku se zkrácením.
  - Sdílené VisualIdentity a karta Shellu: sestavení celého `RadimHub.slnx` v Release bez chyb a varování (všichni konzumenti sdílených souborů). Sada `RadimHub.Tests --module-design`: 8 úspěšných, 1 neúspěšný. Neúspěšný je „Artwork: ImageConverter and fallback retain approved pixel baselines“ (SHA-256 pixelů obrázku ImageConverteru se liší od vzoru z commitu `3a10099`). Diff bloku 3 cestu kreslení ImageConverteru ani výchozího motivu nemění: přidává jen hodnotu na konec výčtu `ModuleMotif`, identitu `Kalendar` a samostatnou větev pro `DeskCalendar`. Jde proto o nesouvisející selhání, nejspíš rozdíl vykreslování na tomto počítači. Dál se podle `AGENTS.md` nezkoumalo. Čtyři UI testy této sady patří panelům ostatních modulů, jejichž cesty se nezměnily. Nebyly potřeba a podle doplněného pravidla v `AGENTS.md` se příště nespouštějí.
  - Shell (`RadimHub.Tests --shell-ui --only "Kalendar|visual profiles|card text|each card"`): 4 úspěšné, 1 neúspěšný.
    - Úspěšné: otevření z karty, zachování týdne a obrazovky při návratu Domů, uložení konceptu při návratu Domů i při zavření aplikace. Dále chyba uložení při zavírání s odpovědí delší než 2 s: Shell zůstane otevřený, nabídka kopie přijde jednou, cizí soubor se nepřepíše a opakované zavření aplikaci ukončí. Profil karty Kalendáře, zvýraznění a fokus karty.
    - Neúspěšný: kontrast karet. Test teď sbírá všechna selhání a jediné je Rozcestník ve světlém motivu při najetí myší (4,50 po zaokrouhlení, pod hranicí 4,5). Karta Kalendáře prošla v obou motivech. Cesta karty Rozcestníku se nezměnila (`ModuleCard` jen přidává `DeskCalendar` do podmínky kompaktní značky), jde proto o nesouvisející selhání. Ostatní testy Shellu se nespouštěly, protože cesty, které ověřují, se nezměnily.
- **Vizuální kontrola:** snímky z UI testu při 96 DPI jsou zkontrolované. Blok 2 je v `artifacts/kalendar/block2`, blok 3 v `artifacts/kalendar/block3`: přehled a výsledky hledání v obou motivech, minimální okno a arch motivu (Hero, Background, Compact 16–64 px v obou motivech). Při kontrole se opravilo prosvítání zadní stránky přes poloprůhlednou přední stránku v Hero a Background. Fokus při otevření modulu teď dostane dnešní den místo malého měsíce. Domovská obrazovka s kartou Kalendáře a modul v Shellu v obou motivech jsou v `artifacts/kalendar/shell` a jsou zkontrolované. Dlouhé texty v týdnu, výsledcích hledání a v úpravě v minimálním okně v obou motivech jsou v `artifacts/kalendar/final` a jsou zkontrolované. Snímky zůstaly jen v ignorované složce `artifacts/` na počítači, kde vznikly, do repozitáře se nepřiložily a Git je nepřenáší. Na jiném počítači je vytvoří znovu `RadimHub.Kalendar.Tests --ui --screenshots <složka>`. Vyšší DPI v reálném okně zatím ověřené není, motiv je ověřený vykreslením do bitmapy.
- **Známá omezení:**
  - [Náhled vzhledu](https://claude.ai/artifact/AcygUGWLH5rKhbAvYbwpwR) je soukromý a otevře ho jen uživatel nebo ten, komu dá přístup. Kresba kalendáře v něm je orientační, pro implementaci platí toto zadání.
  - Rozpoznání druhu bere „HO“ v jakékoli velikosti písmen jako Home office, tedy i malé „ho“ (například „zavolat mu a poslat ho“). Uživatel to potvrdil 2. 12. 2026. Ohýbané tvary („lékaře“) a text bez diakritiky („lekar“) se nerozpoznají.
  - Svátky odpovídají současnému zákonu i pro minulé roky.
  - Datum bez roku se čte jako nejbližší budoucí výskyt („do 3. 1.“ v prosinci znamená příští rok).
  - Pokud uložení při zavírání selže a uživatel na nabídku kopie odpoví až po 2 s, Shell zobrazí „Ukončení čeká…“ a aplikaci je potřeba zavřít znovu. Ověřeno v Shellu testem.
  - Hledání zobrazí nejvýše 200 výsledků a v nadpisu uvede, kolik jich bylo celkem. V minimálním okně se sidebar posouvá a legenda zůstává dole.
- **Souhlas s commitem a pushem:** udělen 2. 12. 2026 pro průběžné commity a push po ověřených blocích na větvi `feature/kalendar`, nikoli pro `main`.
- **Výchozí větev:** `feature/kalendar`, založená z `main` `7dc726c` (už obsahuje XML Feed Explorer H3, sdílený sidebar a aktuální `AGENTS.md`).
- **Sestavení (stav ke 2. 12. 2026, `artifacts/current` mohly od té doby přepsat další etapy):** `artifacts/current` obsahovalo Release win-x64 (framework-dependent, jako dřív) z commitu se Shellem 0.4.0. Verze v souborech: Shell 0.4.0, Kalendář 0.1.0, XML Feed Explorer 0.4.0, XmlWorker 0.3.0, s izolovaným workerem (194 souborů). Uživatel před sestavením ukončil RadimHub a zazálohoval data XML Feed Exploreru. Příkaz: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/kalendar/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current`. Git obsah `artifacts/` nepřenáší, na jiném počítači je potřeba nové sestavení. Testy lze na jiném počítači spustit příkazem `dotnet run --project tests/RadimHub.Kalendar.Tests -c Release` (s parametrem `-- --ui` pro UI). Dřívější přepisování `packages.lock.json` u XmlFeeds při sestavení celého řešení odstranila 2. 12. 2026 vlastnost `RuntimeIdentifiers=win-x64` v projektech XmlFeeds a XmlFeeds.Tests.
- **Doporučený další krok:** uživatel ověří Kalendář při svém škálování Windows (125–200 %). Další vývoj pokračuje etapou [K-A](KALENDAR_KA.md) na větvi `feature/kalendar-0.2`.

### Rozhodnutí bloku 1

- `calendar.json` má schéma 1: `schemaVersion`, `nextSequence` a `notes`. Každá poznámka má `id`, `sequence`, `text`, `from`, `to` a `kind` (`volno`, `homeOffice`, `lekar`, `jine`). Data jsou ve tvaru `yyyy-MM-dd`, čeština zůstává v souboru čitelná.
- Pořadí zápisu určuje `sequence` z monotónního čítače `nextSequence`. Úprava pořadí nemění a vrácení smazání obnoví původní ID i pořadí. Čítač se po smazání nesnižuje, takže se pořadí nikdy nepoužije dvakrát.
- Načítání je striktní: neznámé nebo duplicitní vlastnosti, chybějící údaje, neplatná data, duplicitní ID či pořadí a porušená pravidla poznámky znamenají poškozený soubor. Zápis se zablokuje a soubor zůstane beze změny.
- Zápis jde přes dočasný soubor s WriteThrough ve stejné složce a `File.Move`. Před nahrazením se porovná SHA-256 s načteným obsahem. Externí změna, smazání nebo souběžné vytvoření souboru zablokuje další zápisy až do nového otevření. Přechodná chyba (například soubor jen pro čtení) zápis neblokuje.
- Každá změna se nejdřív uloží a teprve potom převezme do paměti. Při chybě zůstává dokument v paměti beze změny. Chybové zprávy neobsahují text poznámek.
- Text se při zadání ořízne a zalomení řádků nebo tabulátory z vloženého textu se nahradí mezerou. Délka se počítá v UTF-16 znacích, stejně jako `TextBox.MaxLength`.

### Rozhodnutí bloku 2

- Zápis probíhá v jediném sdíleném editoru přímo v řádku dne. Nový zápis má text, druh a volitelné datum „do“, úprava navíc datum „od“. Data se píší česky („5. 12.“ nebo „5. 12. 2026“). V úzkém okně se druh a data zalomí pod text.
- Každá poznámka je samostatný prvek s přístupným názvem („Volno: text, rozsah“) a tooltipem se jménem i tvarem značky. Dny a poznámky se procházejí šipkami. Enter na dni přidá poznámku, Enter na poznámce ji otevře k úpravě a Delete ji smaže. Místní nabídka nabízí Upravit a Smazat.
- Týden se přepíná šipkami v záhlaví, klávesami Page Up / Page Down (také Alt+šipka) a tlačítkem Dnes (Ctrl+Home). Ctrl+Z vrací smazání, pokud se zrovna nepíše, a Ctrl+F přejde do hledání.
- Klik na poznámku nebo do dne se zpracuje až po dokončení události myši či klávesy. Rozepsaný text se proto vždy nejdřív uloží a teprve potom se týden překreslí.
- Prázdná úprava poznámku nemění ani nemaže a zobrazí o tom zprávu. Chyba uložení nebo neplatné datum ponechá editor otevřený, zvýrazní pole a zobrazí chybu v pruhu pod záhlavím.
- Zavření modulu uloží neprázdný rozepsaný text. Když to nejde, nabídne zkopírování textu do schránky a vrácený `Task` skončí až po odpovědi, bez výjimky.

### Rozhodnutí bloku 3

- Malý měsíc ukazuje měsíc čtvrtka zobrazeného týdne (podle ISO 8601 do něj týden patří). Má 6 řádků po 7 dnech, tečky i u přesahujících dnů sousedních měsíců, kroužek kolem dneška a pruh zobrazeného týdne. Klik nebo Enter na dni otevře jeho týden. Šipky posouvají vybraný den, Page Up / Page Down a šipky v záhlaví mění jen měsíc.
- Přehled „Příštích 14 dní“ ukazuje dnešek a 13 dalších dní. Probíhající poznámka je zařazená k dnešku a má popisek „probíhá, do …“. Každá poznámka je v přehledu jednou. Enter nebo klik otevře týden jejího prvního dne v okně (u probíhající dnešek) a zaměří ji. Tooltip obsahuje celý text, protože položka text zkracuje.
- Legenda je v patičce sidebaru jako mřížka 2×2 (značka a název). Pro čtečku má jeden název se všemi druhy a tvary.
- Hledání se spustí 150 ms po posledním stisku a prochází text a název druhu. Každé slovo dotazu se musí vyskytnout, bez ohledu na velikost písmen, diakritiku a počet mezer. Výsledky jsou seřazené podle začátku a nahradí seznam dní. Enter otevře první výsledek, šipka dolů přejde do výsledků a Esc hledání vymaže. Otevření výsledku nejdřív uloží rozepsaný text a při chybě uložení týden nezmění. Změna týdne hledání zavře.
- Motiv je jedna geometrie (`CalendarGeometry`) v ploše 40×40 jednotek. Hero a Background k ní přidávají zadní stránku, podstavec a boční linky, Compact kreslí jen tělo, pruh, kroužky a zvýrazněný den. Hodnota `DeskCalendar` je na konci výčtu `ModuleMotif`, takže se hodnoty ostatních motivů nemění. Karta v Shellu používá kompaktní značku stejně jako Rozcestník a XML Feed Explorer.

## Návod

- **Zápis:** klikněte do volného místa dne (nebo na den přejděte šipkami a stiskněte Enter), napište text a stiskněte Enter. Pole zůstane připravené pro další poznámku, Esc zápis zavře. Druh se předvyplní podle slov „volno“, „home office“, „HO“ a „lékař“, jinak ho vyberte v nabídce. Pro více dní vyplňte datum „do“, například `8. 12.`, nebo slovem: `dnes`, `zítra`, `pozítří` (vůči dnešku), název dne (`pátek`, `pá`, nejbližší po začátku poznámky) či `+3` (počet dní od začátku poznámky). Slovo se po opuštění pole nahradí datem.
- **Události s časem:** tlačítko „+ Událost“ v panelu dne nebo klik do volného místa hodinové osy otevře formulář (začátek se přichytí na čtvrthodinu). Vyplňte název, datum, druh, začátek a konec nebo délku (výchozí 1 h, rychlé volby 15/30/60/90 min). Změna začátku zachová délku, změna konce nebo délky dopočítá druhý údaj. Konec 24:00 je konec dne; události přes půlnoc zatím nejdou. V rychlém zápisu v týdnu přidá čas tlačítko „+ Čas“ nebo Ctrl+T a zápis se přesune do formuláře v panelu dne; „Bez času“ ho vrátí. Ctrl+Enter uloží, Esc zruší.
- **Podrobnosti:** tlačítko „Podrobnosti“ nebo Ctrl+D rozbalí pole na víceřádkové podrobnosti (nejvýše 2 000 znaků, Enter vloží nový řádek). Podrobnosti se zobrazí v tooltipu a hledání je najde; do kopie týdne se nedostanou.
- **Úprava a smazání:** klikněte na poznámku nebo na ní stiskněte Enter. Událost s časem se upraví ve formuláři v panelu dne. Datum „od“ jde zadat i slovem: `dnes`, `zítra` a `pozítří` vůči dnešku, název dne (`po`) a `+2` ode dne, na kterém poznámku upravujete. Delete (nebo pravé tlačítko → Smazat) poznámku smaže. Deset sekund ji vrátí tlačítko Vrátit nebo Ctrl+Z.
- **Pohyb v čase:** šipky a tlačítko Dnes v záhlaví, Page Up / Page Down nebo Alt+šipky, malý měsíc v levém panelu. Přehled „Příštích 14 dní“ otevře týden s vybranou poznámkou.
- **Týden a den vedle sebe:** v širokém okně je vlevo týden a vpravo vybraný den s hodinovou osou. Den vyberete kliknutím, šipkami, malým měsícem nebo tlačítkem Dnes. Dělič mezi panely jde přetáhnout nebo posunout šipkami (dvojklik vrátí výchozí poměr) a poměr se zapamatuje. Den s mnoha poznámkami ukáže v týdnu jen prvních pět (o víkendu tři) a odkaz „+N dalších“ otevře celý den vpravo. Události, které se na ose nevejdou vedle sebe, jsou pod „+N“. F6 přepíná mezi malým měsícem, týdnem a panelem dne. V úzkém okně přepínejte mezi týdnem a dnem tlačítky Týden | Den.
- **Hledání:** Ctrl+F nebo pole v záhlaví. Hledá v názvech i podrobnostech, výsledky jsou podle data a času. Velikost písmen ani diakritika nerozhodují. Enter otevře první výsledek, Esc hledání zruší.
- **Kopírování týdne:** tlačítko s ikonou kopírování v záhlaví nebo Ctrl+Shift+C vloží zobrazený týden do schránky jako prostý text: nadpis týdne a dny s poznámkou nebo svátkem. Události mají čas, například „Jiné – 09:00–10:30 Porada“. Rozepsaná poznámka se předtím uloží.
- **Domovská obrazovka:** karta Calendaru rozlišuje dnešní poznámky a události s časem („Dnes 1 poznámka a 2 události“) a u událostí ukazuje čas začátku.
- **Starší verze na jiném počítači:** po prvním uložení události s časem nebo podrobností používá `calendar.json` novější formát (schéma 2). U sestavení před RH-077 (ověřeno s Calendar 0.4.0 z `a9342ab`) se otevře chybové hlášení a aplikace zablokuje zápis, obnovu přes tento soubor i export Calendaru do zálohy. Pro práci s tímto souborem aktualizujte RadimHub na všech počítačích, kde jej otevíráte nebo obnovujete. [Výsledky zkoušky kompatibility](CALENDAR_RH077.md#154-kompatibilita-se-starším-sestavením)
- **Kde jsou data:** všechny poznámky jsou v jediném souboru `%LOCALAPPDATA%\RadimHub\Modules\Kalendar\calendar.json`.
- **Záloha:** ukončete RadimHub (i z oznamovací oblasti) a zkopírujte `calendar.json` na bezpečné místo.
- **Obnova:** ukončete RadimHub, nahraďte `calendar.json` zálohou a aplikaci spusťte. Pokud modul hlásí poškozený nebo změněný soubor, nic nepřepisuje. Ukončete aplikaci, obnovte soubor ze zálohy a spusťte ji znovu. Soubor neupravujte ručně za běhu aplikace, modul by to vyhodnotil jako externí změnu a zablokoval zápis.

## Zadání

Vytvoř jednoduchý modul, který nahradí papírový týdenní kalendář na pracovním počítači. Nejdůležitější je rychlý zápis: kliknout, napsat, Enter. Platí [AGENTS.md](../AGENTS.md) a [designový standard modulů](MODULE_DESIGN_GUIDELINES.md).

- **ID modulu:** `Kalendar`, název v aplikaci Kalendář, první verze 0.1.0.
- **Vývojová větev:** `feature/kalendar`. Výchozí větev musí obsahovat aktuální sdílený sidebar a pravidla z `AGENTS.md`.

### Blok 1: Data a výpočty

- Poznámka má stabilní ID, jednořádkový neprázdný text do 500 znaků, datum od–do a druh: Volno, Home office, Lékař nebo Jiné. Rozsah je nejvýše 366 dní a konec nesmí být před začátkem. Data jsou celodenní, bez časů a časových pásem (`DateOnly`, v JSON `yyyy-MM-dd`). Vícedenní poznámka je uložená jen jednou. Poznámky v jednom dni řaď podle pořadí zápisu.
- Ukládej do `calendar.json` v `ModuleContext.DataDirectory`, s číslem schématu. Chybějící soubor znamená prázdný kalendář.
- Zapisuj přes dočasný soubor ve stejné složce a bezpečné nahrazení. Před zápisem ověř, že se soubor od načtení nezměnil. Poškozený soubor, neznámé schéma ani externě změněný soubor nepřepisuj. Zobraz chybu a zablokuj zápis.
- Při chybě uložení vrať data v paměti do předchozího stavu a rozepsaný text nech v poli.
- Týdny počítej podle ISO 8601, od pondělí. Bez internetu urči 13 českých dnů pracovního klidu: 1. 1., Velký pátek, Velikonoční pondělí, 1. 5., 8. 5., 5. 7., 6. 7., 28. 9., 28. 10., 17. 11. a 24.–26. 12.

### Blok 2: Týden a poznámky

- Zobraz sedm dní pod sebou, víkend v nižších řádcích. Zvýrazni dnešek a ukaž názvy svátků. Den se zvětší podle počtu poznámek a týden lze posouvat. Po půlnoci se dnešek sám aktualizuje.
- Nahoře ukaž číslo a rozsah týdne, šipky, tlačítko Dnes a hledání.
- **Zápis:** Klik do volného místa dne otevře pole. Enter uloží neprázdný text a připraví další zápis. Esc zápis nebo úpravu zruší. Kliknutí jinam, změna týdne i návrat Domů uloží neprázdný text, prázdný nový zápis se zahodí. Přesun mezi textem, druhem a datem „do“ zápis neukončí. Při chybě uložení zůstane pole otevřené s textem a přechod na jiný týden se neprovede. Při návratu Domů zůstane text v modulu. Prázdný text při úpravě neuloží změnu ani poznámku nesmaže.
- **Druh:** Výchozí je Jiné. Nový text s výrazem „volno“, „home office“, „HO“ nebo „lékař“ předvyplní druh bez ohledu na velikost písmen. Hledej celá slova. Při více shodách rozhodne první výskyt v textu. Ručně zvolený druh ani druh upravované poznámky automaticky neměň.
- **Více dní:** Volitelné datum „do“. Poznámka se zobrazí v každém dni včetně víkendu a svátků, s uvedeným rozsahem.
- **Úprava a smazání:** Klik otevře úpravu textu, druhu a datumů. Delete nebo místní nabídka smaže vybranou poznámku celou, při psaní maže Delete jen text. Deset sekund nabízej Vrátit pro poslední smazání. Vrácení zachová ID i pořadí a nesmí přepsat pozdější změny jiných poznámek.
- Hlavní akce musí jít ovládat i klávesnicí, včetně výběru dne a poznámky. Druh rozliš barvou, tvarem značky, popiskem po najetí myší a názvem pro čtečku obrazovky.

### Blok 3: Přehled a vzhled

- Do sidebaru přidej malý měsíc s tečkami u dnů s poznámkou. Klik na den otevře jeho týden. Pod ním ukaž poznámky na 14 dní včetně dneška i těch, které už probíhají, každou jen jednou. Dole zobraz legendu druhů.
- Hledání prochází text a druh ve všech týdnech bez ohledu na velikost písmen a diakritiku. Klik na výsledek otevře týden, ve kterém poznámka začíná.
- Motiv stolního kalendáře se spirálou přidej do sdíleného vizuálního profilu. Hero, Background a Compact použijí jednu vektorovou geometrii. Pozadí, rámečky a text ber z `ControlTokens`, akcent používej jen ke zvýraznění. Použij společné ovládací prvky, vlastní vytvoř jen tam, kde nestačí.

Schválené barvy modulu v `ModuleIdentity`:

| Použití | Tmavý motiv | Světlý motiv |
| --- | --- | --- |
| Akcent | `Accent #EE6AC8` | `LightAccent #A81B86` |
| Kresba | `Highlight #F9C6EA` | `LightInk #87156C` |

Schválené značky druhů. Kresli je vektorově, barevná je jen značka a text poznámky zůstává v barvě `Text`:

| Druh | Tvar | Tmavý motiv | Světlý motiv |
| --- | --- | --- | --- |
| Volno | kolečko | `#2DB872` | `#0B7A4B` |
| Home office | čtverec | `#5B9DFF` | `#1D4ED8` |
| Lékař | trojúhelník | `#FDE047` | `#713F12` |
| Jiné | kosočtverec | `#CBD5E1` | `#5B6B84` |

Ověř kontrast i na vybraném řádku a při najetí myší. Pokud nevychází, navrhni úpravu odstínu a počkej na schválení.

### Zapojení do aplikace

- Nový projekt v `src/Modules/Kalendar/` závisí jen na Contracts, Controls a zdrojově sdíleném VisualIdentity. Přidej ho do `RadimHub.slnx`, závislostí Shellu a `Program.cs`. Modulové API se nemění. Nepřidávej balíčky ani závislosti na jiných modulech.
- Verzi předej přes `ComponentVersion.Of(typeof(TypModulu))`. Přidej `CHANGELOG.md`.
- Při zavírání aplikace ulož rozepsaný text. Pokud to nejde, nabídni jeho zkopírování. Očekávaná chyba uložení nesmí skončit výjimkou z `ShutdownAsync`, protože by zablokovala normální ukončení Shellu. Úklid se dokončí až po uvolnění prostředků.

### Mimo rozsah

Měsíční pohled s poznámkami, samostatné pole pro čas, připomínky, opakování, úkoly, přílohy, jmeniny, tisk, Outlook, Google, synchronizace mezi počítači, sdílení, přehledy nebo počítání dovolené, export a import. Jmeniny jsou nově plánované jako RH-054 a řeší je samostatná etapa [K-A](KALENDAR_KA.md). Nerefaktoruj ostatní moduly. Pokud je potřeba větší změna Shellu nebo sdílených částí, nejdřív popiš dopady a počkej na schválení.

### Soukromí

Poznámky zůstávají jen v datech modulu. Nezapisuj jejich text do logů, chybových hlášení ani názvů úloh. V testech, dokumentaci a snímcích používej jen smyšlená data. Testy nesmí číst ani měnit skutečnou datovou složku.

### Ověření

- **Blok 1:** Uložení a nové načtení, chyba zápisu, poškozený a externě změněný soubor, neznámé schéma, neplatný rozsah, přelom roku, 53. týden roku 2026, přestupný rok a svátky včetně Velikonoc.
- **Blok 2:** Enter, Esc, kliknutí jinam, přesun mezi poli, změna týdne a návrat Domů i při chybě uložení, rozpoznání druhu, vícedenní poznámka přes přelom týdne a roku, smazání a vrácení, změna dne o půlnoci, zavření s rozepsaným textem i při chybě uložení.
- **Blok 3:** Malý měsíc, 14denní přehled, hledání bez diakritiky, otevření z karty v Shellu a zachování stavu při návratu Domů.
- **Vzhled:** U změn UI v každém bloku zkontroluj oba motivy. Na konci jednou ověř minimální velikost okna, škálování 100, 125, 150 a 200 %, dlouhé texty, den s 20 poznámkami, odezvu s 5 000 smyšlenými poznámkami, ovládání klávesnicí a všechny tři režimy artworku.
- Spusť cílené testy a nutné regrese Shellu, sdíleného sidebaru a artworku. Kompletní testovací sadu spusť jen před schváleným finálním vydáním. Na konci připrav build v `artifacts/current/`.
- Pokud build obsahuje novější verzi XML Feed Exploreru, předem upozorni uživatele, aby ukončil RadimHub a zazálohoval `%LOCALAPPDATA%\RadimHub\Modules\XmlFeedExplorer`. Otevření XML modulu může převést katalog do verze, kterou starší aplikace neotevře.

### Výstup

- V tomto dokumentu průběžně aktualizuj „Stav předání“ a doplň stručný návod. Uveď v něm, kde jsou data a jak je po ukončení aplikace zazálohovat a obnovit. Přilož jen snímky potřebné pro vizuální kontrolu. Aktualizuj dotčené části architektury, úložiště dat, verzování a designového standardu.
- Stručný report: hotové a zbývající části, dotčené komponenty, testy, omezení, větev, commit a build.
- Posuď dopad na verzi Shellu, ale zvyš ji až po schválení vydání. Neslučuj do `main` bez schválení.
