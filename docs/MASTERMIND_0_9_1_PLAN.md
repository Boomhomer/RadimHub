# Mastermind 0.9.1: motivy, palety, editor motivu a šablony

**Stav: rozpracováno na větvi `feature/mastermind-0.9.1`.** Návrh rozsahu, testování a akceptace schválil Radim 1. 1. 2027. Navazuje na [rozdělení v plánu 0.9.0](MASTERMIND_0_9_0_PLAN.md#p2-rozdělení-na-tři-vydání) a návrh [6-motivy-0.9.1.png](design/mastermind-090/6-motivy-0.9.1.png).

**Základ:** vydaný Mastermind `0.9.0` (`main` `7159ce0`).

## 1. Záměr

- Jedním kliknutím přepnout vzhled mapy nebo diagramu na jeden ze 16 výrazně odlišných motivů bez ručního přebarvování uzlů.
- Upravit si vlastní motiv (pozadí, kořen, hlavní větve, podtémata, písmo, tvary, spojnice) s okamžitým živým náhledem na ukázkové mapě i na aktuálním listu, uložit ho do knihovny a přenést přes `.mmstyle.json`.
- Jeden uživatel, Windows 11, mapy běžně do 50 témat (výjimečně kolem 200).

## 2. Schválený rozsah

Všechny změny zůstávají uvnitř `src/Modules/Mastermind` (žádné změny ve společných částech `Shell`, `Core`, `Contracts`, `Controls`, `Backup`, `Restore`). Formát `.mmind` zůstává **verze 7**, balíček `.mmstyle.json` **verze 1** a katalog `library.mmpack` beze změny schématu.

1. **8 nových továrních motivů (celkem 16)** podle návrhu [6-motivy-0.9.1.png](design/mastermind-090/6-motivy-0.9.1.png):
   - `Executive`, `Vintage` (`Georgia`), `Midnight` (tmavé plátno), `Pastel` (kapsle + spárovaná paleta `Pastelové spektrum`), `Monochrome` (ostré obdélníky + lomené spojnice), `Bauhaus` (ostré obdélníky + silné lomené spojnice + spárovaná paleta `Primární`), `Botanical` (`Georgia` + kapsle), `Nordic Pro` (chladná šedozelená, odlišená od `Severský`).
   - Původních 8 motivů zůstává beze změny. Výběr motivu z galerie je jedna logická operace Zpět a zachovává lokální výjimky (`LocalStyle`).
   - Galerie motivů zobrazí 16+ motivů přehledně (posuvník v nabídce i dostatečný prostor v inspektoru) a miniatury věrně vykreslí tvar spojnic a paletu.
2. **8 nových továrních palet větví (celkem 14)** bez kolizí názvů se stávajícími 6:
   - `Kancelář`, `Teplá země`, `Hluboký oceán`, `Pastelové spektrum`, `Odstíny šedi`, `Primární`, `Botanická`, `Arktická`.
3. **Editor motivu s živým náhledem (`ThemeEditorDialog`)**:
   - Dostupný z galerie motivů (*Editor motivů…*) i z inspektoru plátna.
   - Seznam továrních i vlastních motivů (*Nový*, *Odvodit kopii*, přejmenování a uložení, *Odstranit*, ochrana továrních názvů, limit 64 vlastních motivů).
   - Živý náhled kreslený skutečným `Renderer`em (SkiaSharp) s přepínačem **Ukázková mapa / Aktuální list**.
   - Úprava existujících vlastností `MapTheme` + `Style`: barva plátna a odděleně záložky **Kořen / Hlavní téma / Podtéma** (tvar, výplň, barva textu, obrys + tloušťka + styl čáry, písmo + velikost + tučně/kurzíva, odsazení, spojnice: křivka/přímka/lomená, barva, tloušťka).
   - *Použít na list* provede jednu operaci Zpět se zachováním `LocalStyle`; *Zrušit / Zavřít* nic nezmění; úprava vlastního motivu nemění již uložené mapy.
4. **4 nové tovární šablony (celkem 20)**:
   - `PESTLE` (Analýza), `Projektový plán` (Plánování), `Produktová roadmapa` (Plánování), `Porovnání variant` (Analýza).
   - Všechny plně editovatelné mapy; v galerii šablon doplněny všechny existující kategorie včetně `Postup` a `Souvislosti`.

**Mimo rozsah:** nové vizuální efekty mimo stávající renderer, vlastní SVG ikony/ilustrace (`0.9.2`), práce s velkou mapou (`0.9.3`), rodokmen a další diagramy (`0.10.0`), změny Shellu nebo motivu aplikace.

## 3. Testy a akceptace

- **Nová cílená sada `--mastermind-091`:** 16 motivů (validita, odlišnost, 1 krok Zpět, zachování `LocalStyle`, spárovaná paleta), 14 palet bez kolizí, `ThemeEditorDialog` (vytvoření, kopie, přejmenování, uložení, odstranění, zrušení beze změny, živý náhled), 20 šablon včetně 4 nových, přenos vlastního motivu přes `.mmstyle.json` do čistého profilu, otevření starých map v1–v7 beze změny.
- **Relevantní stávající sady:** `--mastermind-gs`, `--mastermind-gs-rf`, `--mastermind-gs-storage`, `--mastermind-090`, `--mastermind-backup`, `--mastermind` (a `--settings-modernization` při vydání). Plná regrese celé aplikace se nespouští (společné části se nemění).
- **Vizuální kontrola skutečného okna:** galerie motivů, editor motivu (světlý/tmavý režim, malé okno), 8 nových motivů na reálné mapě proti [6-motivy-0.9.1.png](design/mastermind-090/6-motivy-0.9.1.png) a 4 nové šablony.

## Stav předání

- **1. 1. 2027:** implementace dokončena a ověřena na větvi `feature/mastermind-0.9.1` (připraveno ke schválení sloučení a vydání `0.9.1`).
- **Dokončeno:**
  - **16 továrních motivů** (`MapTheme.cs`): původních 8 beze změny + 8 nových (`Executive`, `Vintage`, `Midnight`, `Pastel`, `Monochrome`, `Bauhaus`, `Botanical`, `Nordic Pro`) podle [6-motivy-0.9.1.png](design/mastermind-090/6-motivy-0.9.1.png). `Pastel` a `Bauhaus` nastavují v jednom kroku Zpět spárovanou paletu (`Pastelové spektrum`, `Primární`); přepnutí na nespárovaný motiv spárovanou paletu čistě vymaže bez ztráty `LocalStyle`.
  - **14 továrních palet větví** (`StyleSystem.cs`): původních 6 beze změny + 8 nových bez kolizí názvů (`Kancelář`, `Teplá země`, `Hluboký oceán`, `Pastelové spektrum`, `Odstíny šedi`, `Primární`, `Botanická`, `Arktická`).
  - **Editor motivů s živým náhledem** (`ThemeEditorDialog.cs`, dostupný z galerie motivů, nabídky motivů i inspektoru plátna): živý náhled kreslený skutečným SkiaSharp `Renderer`em s přepínačem *Ukázková mapa / Aktuální list*, oddělená úprava plátna a úrovní *Kořen / Hlavní téma / Podtéma*, CRUD vlastních motivů s ochranou továrních názvů a limitem 64, *Použít na list* jako 1 krok Zpět, *Zavřít* bez vedlejšího účinku.
  - **20 továrních šablon** (`MapTemplates.cs`, `TemplateDialogs.cs`): doplněny 4 zbývající šablony (`PESTLE`, `Projektový plán`, `Produktová roadmapa`, `Porovnání variant`) + opraven filtr kategorií v `TemplateGalleryDialog` o chybějící `Postup` a `Souvislosti`.
  - **Žádné změny společných částí** (`Shell`, `Core`, `Contracts`, `Controls`, `Backup`, `Restore`), formát `.mmind` zůstává v7 a `.mmstyle.json` v1.
- **Výsledky testů (Release, 0 varování, 0 chyb):**
  - `--mastermind-091`: **3/3 PASS**
  - `--mastermind-gs`: **5/5 PASS** (včetně 200-uzlového výkonu `2 ms`)
  - `--mastermind-gs-rf`: **4/4 PASS**
  - `--mastermind-gs-storage`: **1/1 PASS** (migrace 0.6.0, 63+128+32 Backup V2 round-trip)
  - `--mastermind-090`: **4/4 PASS**
  - `--mastermind-backup`: **1/1 PASS**
  - `--mastermind`: **81/81 PASS**
  - **Vizuální kontrola:** všech 8 nových motivů na ukázkové mapě *Výlet*, 4 nové šablony, galerie motivů (světlo/tma) i `ThemeEditorDialog` (světlo/tma/malé okno `820×560`). Zjištěné drobné vady rozvržení v dialogu (oříznutí *Smazat*, výška číselníku a šířka výběru režimu náhledu) byly opraveny a znovu ověřeny.
- **Neprovedené / čeká na vydání:** `--settings-modernization` (po aktualizaci `CHANGELOG.md` při vydání), verze `0.9.1`, aktualizace `INDEX`/`ROADMAP`/`MODULE_VERSIONING`, merge do `main` a publikace do `artifacts/current`.
- **Další krok:** po schválení sloučit do `main`, vydat Mastermind `0.9.1`, a pokračovat návrhem `0.9.2`.
