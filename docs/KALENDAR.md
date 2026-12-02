# Modul Kalendář

## Stav předání

**Implementace nezačala. Začít lze až na výslovný pokyn uživatele.**

- **Dokončené požadavky:** žádné. Hotový je jen návrh. Uživatel ho včetně barev a značek schválil 1. 12. 2026.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:** bloky 1–3, zapojení do aplikace a závěrečné ověření.
- **Testy:** žádné testy modulu neproběhly. Kontrast barev je jen spočítaný pro plné barvy na základních plochách, v aplikaci ověřený není.
- **Známá omezení:** [náhled vzhledu](https://claude.ai/artifact/AcygUGWLH5rKhbAvYbwpwR) je soukromý a otevře ho jen uživatel nebo ten, komu dá přístup. Kresba kalendáře v něm je orientační. Pro implementaci platí toto zadání.
- **Souhlas s commitem a pushem implementace:** zatím nebyl udělen. Vyžádej si ho při zahájení. Uložení tohoto dokumentu ho nenahrazuje.
- **Výchozí větev:** potvrď s uživatelem při zahájení. Pokud XML větev ještě není v `main`, navržený základ je aktuální `feature/xml-feed-explorer-ui`. Kalendář pak může do `main` až s XML větví nebo po ní.
- **Sestavení:** modul zatím žádné nemá. Na každém počítači bude potřeba nové.
- **Doporučený další krok:** po pokynu uživatele zkontrolovat repozitář podle `AGENTS.md`, potvrdit výchozí větev a souhlasy a začít blokem 1.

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
