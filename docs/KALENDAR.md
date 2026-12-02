# Modul Kalendář

## Stav předání

**Implementace probíhá. Bloky 1 (data a výpočty) a 2 (týden a poznámky) jsou hotové a otestované. Modul zatím není zapojený do Shellu.**

- **Dokončené požadavky:**
  - Blok 1: projekt `src/Modules/Kalendar/RadimHub.Kalendar.csproj` (verze 0.1.0; závislosti Contracts, Controls a zdrojově VisualIdentity). Složka `Data/` obsahuje model poznámky a pravidla (`CalendarNote.cs`), neměnný dokument a striktní JSON (`CalendarDocument.cs`), bezpečné úložiště (`CalendarStore.cs`), pracovní stav s vrácením smazání (`CalendarBook.cs`), předvyplnění druhu (`KindDetector.cs`) a ISO týdny se svátky (`CzechCalendar.cs`).
  - Blok 2: `KalendarModule` (`IModule`, verze přes `ComponentVersion`) a `UI/` obsahuje pracovní plochu týdne (`KalendarWorkspace.cs`), řádky dní a poznámek (`DayRow.cs`), sdílený editor zápisu (`NoteEditor.cs`), barvy a vektorové značky druhů (`KalendarPalette.cs`) a české formáty dat (`DateText.cs`). Součástí je i ukládání rozepsaného textu při zavírání modulu.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:**
  - Blok 3: malý měsíc, přehled na 14 dní a legenda v sidebaru, funkční hledání (pole v záhlaví zatím nic nedělá) a motiv kalendáře v `ModuleIdentity`. Sidebar zatím používá neutrální náhradní kresbu a barvy modulu jsou dočasně v `KalendarPalette`.
  - Zapojení do Shellu (`RadimHub.Shell.csproj`, `Program.cs`) a `CHANGELOG.md`.
  - Závěrečné ověření (DPI, 5 000 poznámek, všechny tři režimy artworku) a sestavení v `artifacts/current`.
- **Testy:** `tests/RadimHub.Kalendar.Tests` je samostatný konzolový projekt bez balíčků a používá jen smyšlená data v dočasných složkách. Výsledky z 2. 12. 2026:
  - Data (`RadimHub.Kalendar.Tests.exe`): 18 úspěšných, 0 neúspěšných. Pokrývají uložení a nové načtení, chybějící soubor, chybu zápisu s návratem stavu, 18 variant poškozeného souboru, neznámé schéma a externí změnu. Dále smazání i souběžné vytvoření souboru, úklid dočasných souborů, smazání a vrácení (10 s, zachování ID a pořadí, pozdější změny), rozpoznání druhu, ISO týdny včetně 53. týdne 2026, přestupné roky, rozsah 366 dní, Velikonoce (9 let) a 13 svátků.
  - UI (`RadimHub.Kalendar.Tests.exe --ui [--screenshots <složka>]`, vyžaduje interaktivní relaci Windows; okno testu je v popředí, během běhu nepište na klávesnici): 15 úspěšných, 0 neúspěšných. Pokrývá Enter a Esc, přesun mezi poli, kliknutí jinam, změnu týdne i návrat Domů při chybě uložení a rozpoznání druhu včetně ručního výběru a úprav. Dále úpravu s prázdným textem, vícedenní poznámku přes přelom týdne a roku (týdny 52, 53 a 1), Delete v textu a na poznámce, vrácení do 10 s, ovládání klávesnicí, změnu dne o půlnoci, poškozený soubor, zavření s rozepsaným textem i při chybě uložení (nabídka kopie, schránka se po testu obnoví), den s 20 poznámkami, nižší víkendy, svátek, minimální okno Shellu a kontrast značek a textu na všech plochách včetně vybraného řádku a řádku pod myší.
  - Jeden běh UI selhal kvůli skutečnému stisku klávesy v okně testu. Opakovaný běh prošel.
  - Ostatní sady se nespouštěly, protože blok nemění Shell ani sdílené komponenty.
- **Vizuální kontrola:** snímky obou motivů (týden s otevřeným zápisem, nabídka Vrátit a úprava vícedenní poznámky v minimálním okně) z UI testu při 96 DPI v `artifacts/kalendar/block2` jsou zkontrolované. Do dokumentace se přiloží až při závěrečném ověření. Vyšší DPI zatím ověřené není.
- **Známá omezení:**
  - [Náhled vzhledu](https://claude.ai/artifact/AcygUGWLH5rKhbAvYbwpwR) je soukromý a otevře ho jen uživatel nebo ten, komu dá přístup. Kresba kalendáře v něm je orientační, pro implementaci platí toto zadání.
  - Rozpoznání druhu bere „HO“ v jakékoli velikosti písmen jako Home office, tedy i malé „ho“ (například „zavolat mu a poslat ho“). Uživatel to potvrdil 2. 12. 2026. Ohýbané tvary („lékaře“) a text bez diakritiky („lekar“) se nerozpoznají.
  - Svátky odpovídají současnému zákonu i pro minulé roky.
  - Datum bez roku se čte jako nejbližší budoucí výskyt („do 3. 1.“ v prosinci znamená příští rok).
  - Pokud uložení při zavírání selže, Shell může zavření nejprve odmítnout a nabídka kopie se zobrazí až po jeho opakování. Zatím ověřeno jen přímým voláním `ShutdownAsync`, ne v Shellu.
- **Souhlas s commitem a pushem:** udělen 2. 12. 2026 pro průběžné commity a push po ověřených blocích na větvi `feature/kalendar`, nikoli pro `main`.
- **Výchozí větev:** `feature/kalendar`, založená z `main` `7dc726c` (už obsahuje XML Feed Explorer H3, sdílený sidebar a aktuální `AGENTS.md`).
- **Sestavení:** modul zatím není zapojený do Shellu, `artifacts/current` se proto nemění. Testy lze na jiném počítači spustit příkazem `dotnet run --project tests/RadimHub.Kalendar.Tests -c Release` (s parametrem `-- --ui` pro UI).
- **Doporučený další krok:** blok 3, tedy sidebar s malým měsícem a přehledem, hledání a motiv kalendáře v `ModuleIdentity`.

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

Měsíční pohled s poznámkami, samostatné pole pro čas, připomínky, opakování, úkoly, přílohy, jmeniny, tisk, Outlook, Google, synchronizace mezi počítači, sdílení, přehledy nebo počítání dovolené, export a import. Nerefaktoruj ostatní moduly. Pokud je potřeba větší změna Shellu nebo sdílených částí, nejdřív popiš dopady a počkej na schválení.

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
