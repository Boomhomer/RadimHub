# Mastermind 0.9.3: práce s velkou mapou

**Stav: rozpracováno na větvi `feature/mastermind-0.9.3`.** Návrh rozsahu, testování a akceptace schválil Radim 1. 1. 2027. Navazuje na vydaný Mastermind `0.9.2` (`main` `2ac988a`) a položku `0.9.3` v [ROADMAP.md](ROADMAP.md).

## 1. Záměr

- Psát a přerovnávat větší mapu (50–200 témat) jako odrážkovou osnovu a jedním kliknutím přepínat zpět na grafickou mapu.
- Zobrazit jen jednu zvolenou větev a filtrovat témata podle textu, stavu, štítku, priority nebo splnění úkolu beze změny uložených dat.
- Otevřít odkazovanou mapu/list/téma přímo kliknutím na značku odkazu na boxíku, vrátit se tlačítkem *Zpět* (`Alt+←`) na původní místo a vyčlenit větev do nové samostatné mapy (na jejím místě zůstane odkaz).

## 2. Schválený rozsah

Všechny změny zůstávají uvnitř `src/Modules/Mastermind` (žádné změny společných částí, formát `.mmind` zůstává **verze 8**).

1. **Osnova (`OutlineView.cs`, přepínač *Osnova* / `Ctrl+Shift+O`):**
   - Živý editovatelný strom nad stejným modelem `Document` a historií `History` (`Enter` sourozenec, `Tab` podtéma, `F2` úprava textu, `Delete` smazání, `Alt+↑/↓` pořadí sourozenců, výběr synchronizovaný s inspektorem, Undo/Redo).
2. **Zobrazení jen jedné větve (`LargeMapTools.cs` + banner na plátně, `Ctrl+Shift+B`):**
   - Nedestruktivní projekce pohledu na zvolenou podvětev s horní lištou *„Zobrazená větev: … · Zobrazit celou mapu (Esc)“*.
3. **Filtr témat (`LargeMapTools.cs` + lišta filtru nad plátnem, `Ctrl+Shift+L`):**
   - Kombinovaný filtr podle textu, stavu, štítku, priority (`P1–P5`) a úkolu (*Hotovo / Nedokončeno*), s přepínačem *Ztlumit ostatní / Skrýt neodpovídající* a počtem shod.
4. **Přímý proklik odkazu na boxíku + tlačítko *Zpět* (`Alt+←`):**
   - Klik přímo na vektorovou značku interního (nebo externího) odkazu na uzlu otevře cíl bez nutnosti jít přes inspektor.
   - Navigační zásobník (až 32 kroků napříč mapami, listy i uzly) a tlačítko *Zpět na předchozí místo* na liště (`Alt+←`).
5. **Nová mapa z větve (`BranchExtractor.ExtractToNewMap`):**
   - Vyčlení zvolenou větev do nové spravované mapy (zachová texty, poznámky, štítky, obrázky, ikony, přílohy, styly i vnitřní vztahy), otevře ji v nové záložce a v původní mapě v jednom kroku Zpět nahradí podtémata uzlu interním odkazem na novou mapu.

## 3. Testy a akceptace

- **Nová cílená sada `--mastermind-093`:** osnova (CRUD + pořadí + Undo/Redo + synchronizace s mapou), focus větve (projekce, návrat beze ztráty dat), filtr (kombinace filtrů + 200-uzlová mapa + ztlumení/skrytí), hit-test a přímý proklik odkazu + návrat přes navigační zásobník napříč listy i mapami, vyčlenění větve do nové mapy (zachování obsahu, prokliknutelný odkaz, 1 krok Zpět).
- **Relevantní existující sady:** `--mastermind-092`, `--mastermind-091`, `--mastermind-090`, `--mastermind-dm`, `--mastermind-nc`, `--mastermind-backup` + vizuální kontrola skutečného okna (osnova, focus banner, lišta filtru, ztlumení/skrytí filtru, světlo/tma, malé okno).

## Stav předání

- **1. 1. 2027:** implementace dokončena a ověřena na větvi `feature/mastermind-0.9.3` (připraveno ke schválení sloučení a vydání `0.9.3`).
- **Dokončeno:**
  - **Živá editovatelná osnova** (`OutlineView.cs`, přepínač *Osnova* / `Ctrl+Shift+O`): odrážkový strom nad stejným modelem `Document` a historií `History` (`Enter` sourozenec, `Tab` podtéma, `F2`/dvojklik přejmenování, `Delete` smazání, `Alt+↑/↓` řazení sourozenců, výběr synchronizovaný s inspektorem, Undo/Redo, plná podpora světlého i tmavého režimu).
  - **Zobrazení jen jedné větve** (`LargeMapTools.cs`, `Workspace.LargeMap.cs`, `Ctrl+Shift+B` a kontextové menu): nedestruktivní projekce pohledu na zvolenou větev s horním bannerem *„Zobrazená větev: … · Zobrazit celou mapu (Esc)“* (funguje na plátně i v osnově).
  - **Filtr témat** (`LargeMapTools.cs`, `Workspace.LargeMap.cs`, `Ctrl+Shift+L` a tlačítko *Filtr*): kombinovaný filtr podle textu, stavu, štítku, priority (`P1–P5`) a úkolu (*Hotovo / Nedokončeno*), režim ztlumení ostatních uzlů i *Skrýt ostatní* se zachováním cesty ke kořeni, zalamování lišty v úzkém okně.
  - **Přímý proklik odkazu na boxíku + tlačítko `← Zpět`** (`Renderer.cs`, `Workspace.Input.cs`, `Workspace.NodeContent.cs`, `Workspace.LargeMap.cs`): klik na vektorovou značku interního/externího odkazu přímo na uzlu (kurzor ruky + zvýraznění při najetí), navigační zásobník až 32 kroků napříč mapami/listy/uzly a tlačítko `← Zpět` na liště (`Alt+Backspace` / `BrowserBack`; `Alt+šipky` zůstává řazení sourozenců).
  - **Nová mapa z větve** (`BranchExtractor.ExtractToNewMap`, `Workspace.LargeMap.cs`): vyčlení větev do nové spravované mapy v `managed/maps` (zachová poznámky, štítky, obrázky, ikony, přílohy, styly i vnitřní vztahy), otevře ji v nové záložce a v původní mapě v jednom kroku Zpět nahradí potomky větve prokliknutelným odkazem na novou mapu.
  - **Vylepšení galerie motivů** (`Galleries.cs`): 4sloupcová mřížka (4×4 = všech 16 továrních motivů najednou bez posouvání, s posuvníkem při přidání vlastních motivů).
  - **Žádné změny společných částí** ani formátu `.mmind` (zůstává v8).
- **Výsledky testů (Release, 0 varování, 0 chyb):**
  - `--mastermind-093`: **3/3 PASS** (včetně 211uzlového filtru a focusu, vyčlenění větve, přímého odkazu, návratu `Zpět`, osnovy a snímků)
  - `--mastermind-dm`: **9/9 PASS** (včetně `MM-DM-07 nabídky nástrojové lišty`)
  - `--mastermind-092`: **3/3 PASS**
  - `--mastermind-091`: **3/3 PASS**
  - `--mastermind-090`: **4/4 PASS**
  - `--mastermind-nc`: **6/6 PASS**
  - `--mastermind-backup`: **1/1 PASS** (81/81 v běhu)
  - **Vizuální kontrola:** osnova (světlá/tmavá), lišta filtru + banner focusu větve + ztlumení neodpovídajících uzlů (světlé 1280×760 i tmavé úzké 960×640). Zjištěné vady (tmavý text uzlů osnovy po přepnutí motivu a oříznutí lišty filtru bez zalomení) byly opraveny a znovu vizuálně ověřeny.
- **Další krok:** po schválení sloučit do `main`, vydat Mastermind `0.9.3` (publikovat do `artifacts/current` po zavření `RadimHub.Shell`) a pokračovat plánem `0.10.0`.
