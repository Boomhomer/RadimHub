# Nezávislé verzování

*Přehled významných vydání, není úplný; chybí v něm zejména některá vydání z 13. až 19. 12. 2026. Úplnou historii mají soubory `CHANGELOG.md` jednotlivých komponent, v aplikaci je zobrazuje O aplikaci. `RadimHub.ImageDownloading` zatím verzi ani changelog nemá.*

**2. 1. 2027 · [Arcade 0.6.0](../src/Modules/Arcade/CHANGELOG.md) (Hledání min 0.1.0, 2048 0.1.0, Pexeso 0.1.0)**
- **Arcade (`RadimHub.Arcade`)** 0.5.0 → **0.6.0** (MINOR: 2×2 galerie všech čtyř miniher, jednotný pruh hlášení o chybě ukládání, potvrzení přepsání/restartu rozehrané hry, férové rekordy bez nápovědy a zpětně kompatibilní rozšíření `arcade.json` schéma 1 a Backup V2 *Sloučit*/*Nahradit* pro nové hry).
- **Nové samostatně verzované minihry a sdílená knihovna:** **Hledání min (`RadimHub.Arcade.Minesweeper`)** **0.1.0**, **2048 (`RadimHub.Arcade.Game2048`)** **0.1.0**, **Pexeso (`RadimHub.Arcade.Memory`)** **0.1.0** (každá s vlastním `.csproj` a `CHANGELOG.md`) a sdílená knihovna **`RadimHub.Arcade.Common`** **0.1.0**.
- **Beze změny:** `RadimHub.Arcade.Sudoku` (`0.4.0`), `RadimHub.Shell` (`1.6.1`) a všechny ostatní moduly i knihovny.

**2. 1. 2027 · [Shell 1.6.1](../src/RadimHub.Shell/CHANGELOG.md)**
- **Shell (`RadimHub.Shell`)** 1.6.0 → **1.6.1** (PATCH: opravy příkazové palety `Ctrl+P` / `Ctrl+Shift+P` — hledání ve skutečných datech Mastermindu, Heritage, Pathfinderu a Cookbooku, více slov v libovolném pořadí, vynechání archivu/koše/hesel a uvolňování databáze Cookbooku). Formát nastavení ani Backup V2 se nemění.
- **Beze změny:** všechny moduly i knihovny.

**2. 1. 2027 · [Mastermind 0.10.1](../src/Modules/Mastermind/CHANGELOG.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.10.0 → **0.10.1** (PATCH: přejmenování v Osnově neukládá značky, nespojuje řádky a nenechá otevřenou úpravu jiného tématu, dvojklik nesbalí větev; nová mapa z větve funguje i v Síti a Volném rozložení; partneři v Rodokmenu jdou kopírovat, vyjmout i duplikovat; ve zobrazené větvi je nové téma vždy vidět a tažení kreslí jen ji). Formát `.mmind` ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`) a všechny ostatní moduly i knihovny.

**2. 1. 2027 · [Harvester 0.4.0](HARVESTER_0_4_0_PLAN.md)**
- **Harvester (`RadimHub.Harvester`)** 0.3.0 → **0.4.0** (MINOR: výběr fotek v galerii před uložením, změna hlavní fotky s přečíslováním názvů, velký náhled, ovládání klávesnicí a rozdělaný výběr, který přečká zavření aplikace; „Stáhnout bez výběru“ ukládá všechno jako dosud). Formát `harvester.json` ani Backup V2 se nemění, pracovní složka `Vyber` do zálohy nepatří.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`) a všechny ostatní moduly i knihovny.

**2. 1. 2027 · [Harvester 0.3.0](HARVESTER_0_3_0_PLAN.md)**
- **Harvester (`RadimHub.Harvester`)** 0.2.1 → **0.3.0** (MINOR: 18 nových značek malých domácích spotřebičů, Elica vrací fotky místo výkresů, při jediném obrázku na neznámém webu se stránka zkusí i v prohlížeči, u obchodů na Magentu se neberou podobné výrobky a kontrola webů zahrnuje nové značky).
- **ImageProcessing (`RadimHub.ImageProcessing`)** 0.5.0 → **0.5.1** (PATCH: JPEG s daty navíc za koncem obrázku se načte, neúplný se odmítne dál). Ostatní moduly změnu přebírají bez vlastní nové verze.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`) a všechny ostatní moduly i knihovny.

**2. 1. 2027 · [Memoir 0.5.2](../src/Modules/Memoir/CHANGELOG.md)**
- **Memoir (`RadimHub.Memoir`)** 0.5.1 → **0.5.2** (PATCH: opravy chyb, po kterých nešlo ukládat další změny – téma s podstránkou v archivu nebo koši, dlouhý import Markdownu a názvy u hranice 200 znaků; dlouhý import se na Nástěnce nepřekrývá). Formát `memoir.json` ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`), `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Arcade 0.5.0 + Sudoku 0.4.0 (Nezávislé verzování platformy Arcade a jednotlivých miniher)**
- **Arcade (`RadimHub.Arcade`)** 0.4.0 → **0.5.0** (MINOR: oddělení verzování platformy Arcade od jednotlivých her, vyčlenění her do podsložky `Games/*` a zobrazení živého štítku verze hry na kartě v Arcade Domů i v hlavičce Nastavení hry). Formát `arcade.json` (schéma 1) ani Backup V2 se nemění.
- **Sudoku (`RadimHub.Arcade.Sudoku`)** **0.4.0** (nový samostatný projekt s vlastní autoritativní verzí v `.csproj`, vlastní knihovnou `RadimHub.Arcade.Sudoku.dll` a vlastním `CHANGELOG.md`; budoucí změny čistě v Sudoku už nebudou zvedat verzi `RadimHub.Arcade`).
- **Beze změny:** `RadimHub.Shell` (`1.6.0`), `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Arcade 0.4.0 (Herní témata, plastická 3D deska, ikonová lišta, kruhové žetony a animace Sudoku)**
- **Arcade (`RadimHub.Arcade`)** 0.3.0 → **0.4.0** (MINOR: 4 přepínatelná herní témata *Obsidián*, *Teplý papír*, *Půlnoční safír* a *Smaragdový stůl* v horní liště `Vzhled ▾`, ambientní stůl se září, plastická zaoblená 3D deska se šachovnicovými 3×3 sektory a 60 FPS animacemi dokončení/výhry, přepracovaný plovoucí picker se směrovým ukazatelem, herní HUD, vektorová ikonová lišta a kruhové žetony zbývajících čísel `1–9`). Formát `arcade.json` (schéma 1, volitelný klíč `boardTheme`) ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`), `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Arcade 0.3.0 (Plovoucí nabídka čísel a vycentrovaný layout Sudoku)**
- **Arcade (`RadimHub.Arcade`)** 0.2.0 → **0.3.0** (MINOR: odstranění postranního panelu *Číselník*, větší vycentrovaná hrací deska Sudoku s ukazatelem postupu nad ní, tenký 6tlačítkový akční panel a proužek zbývajících číslic `1–9` pod ní, a plovoucí 3×3 nabídka čísel přímo u kliknuté buňky s přepínačem `Číslo | Tužka`, pravým klikem pro poznámky a tlačítkem `Smazat buňku`). Formát `arcade.json` (schéma 1) ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`), `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Arcade 0.2.0 (Vlastní Domů, ruční nastavení a layout Sudoku)**
- **Arcade (`RadimHub.Arcade`)** 0.1.0 → **0.2.0** (MINOR: vlastní domovská obrazovka výběru her, přípravná obrazovka *Sudoku · Nastavení hry* bez automatického spouštění partie/stopek, volba zobrazení stopek a přepracovaný společně vycentrovaný herní layout s kartou *Číselník*, ukazatelem postupu a nabídkou `Možnosti ▾`). Formát `arcade.json` (schéma 1) ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.6.0`), `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Arcade 0.1.0 (Minihry se Sudoku)**
- **Arcade (`RadimHub.Arcade`)** **0.1.0** (první vydání modulu miniher: Sudoku s garantovaně jediným řešením ve 4 obtížnostech + deterministická Denní výzva, 3×3 poznámky tužkou s auto-čištěním, Undo/Redo, nápověda, stopky s pauzou, statistiky, automatické uložení rozehrané partie do `Modules/Arcade/arcade.json` schéma 1 a podpora Backup V2 `Replace`/`Merge`).
- **Shell (`RadimHub.Shell`)** 1.5.0 → **1.6.0** (MINOR: aktivní modul Arcade v nové kategorii *Zábava a minihry* na Domů, vlastní vektorový artwork `SET-R17`, volitelná komponenta v Backup V2 a přibalený changelog v *O aplikaci*).
- **Beze změny:** `RadimHub.Core` (`0.8.1`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · Shell 1.5.0 UX (`RH-017`)**
- **Shell (`RadimHub.Shell`)** 1.4.0 → **1.5.0** (MINOR: Příkazová paleta a read-only globální lokální hledání `Ctrl+P`/`Ctrl+Shift+P` napříč Memoirem, Calendarem, Mastermindem, Heritage, Pathfinderem a Cookbookem; přepínač tmavého/světlého motivu v hlavičce; volitelné obnovení otevřených záložek v *Nastavení › Obecné*; klikací záznamy Calendaru a přímý odkaz *Otevřít zálohy* v InfoCentru i přehledu Domů; aktualizované popisy Scribe/`PdfProcessing`). Formát `settings.json` (`schemaVersion: 1`) ani Backup V2 se nemění.
- **Core (`RadimHub.Core`)** 0.8.0 → **0.8.1** (PATCH: volitelné klíče `restoreTabs` a `lastTabs` v `ShellSettings` / `ShellSettingsStore` při zachování schématu 1).
- **Memoir (`RadimHub.Memoir`)** 0.5.0 → **0.5.1** (PATCH: rychlá poznámka `+ Poznámka` a `+ Checklist` přímo na Domů, `OpenPageById` pro Příkazovou paletu a oprava barvy textu nové prázdné poznámky v tmavém motivu). Formát `memoir.json` ani Backup V2 se nemění.
- **Beze změny:** `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · [Scribe 0.4.0](SCRIBE_0_2_0_PLAN.md) (včetně 0.3.0 Stránky)**
- **Scribe (`RadimHub.PdfConverter`)** 0.2.0 → **0.4.0** (MINOR: spojení etap *0.3.0 Stránky* — interaktivní mřížka náhledů jednoho PDF, přesun přetažením i `Alt+šipkami`, otočení vlevo/vpravo po 90°, odebrání, Zpět/Znovu, přímé uložení, vytažení vybraných a rozdělení po 1 / po N / podle rozsahů — a *0.4.0 Zmenšit a číst* — zmenšení PDF ve třech úrovních s vynecháním průhledných obrázků a zobrazením úspory, PDF na text UTF-8 s českou diakritikou a otevření PDF se známým heslem jen v paměti). Schéma nastavení 2 → **3**, profily 2 → **3** a payload Backup V2 2 → **3** (data a zálohy z 0.1.0 a 0.2.0 čte dál).
- **PdfProcessing (`RadimHub.PdfProcessing`)** 0.2.0 → **0.4.0** (MINOR: `PdfPageEditor`, `PdfSplitRanges`, `PdfCompression`, `PdfTextExtraction`, `PdfUnlock` a podpora hesla v `PdfDocument` nad stávajícím připnutým PDFium).
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · [Memoir 0.5.0](MEMOIR_0_5_0_PLAN.md)**
- **Memoir (`RadimHub.Memoir`)** 0.4.0 → **0.5.0** (MINOR: Knowledge Management — dokumentové barevné štítky, oblíbené, nedávné stránky, historie navigace `←`/`→`, rozšířené hledání včetně archivu/koše, stabilní GUID interní odkazy `memoir://` s detekcí rozbitých cílů a odvozenými zpětnými odkazy `↩ N`, 8 továrních a vlastní šablony, duplikace stránky, lokální historie verzí max. 10/stránku, vratný Archiv a Koš s ochranou médií a připnutých poznámek, bezpečný Markdown import/export a vektorový PDF export přes `SkiaSharp 3.119.4`). Schéma `memoir.json` 3 → **4** a payload Backup V2 3 → **4** (verze 1–3 se dál čtou a obnovují, 0.4.0 novější data odmítne; automatické zálohy s Memoirem čekají na jedno Uložit nastavení).
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · [Mastermind 0.10.0](MASTERMIND_0_10_0_PLAN.md) (včetně [0.9.3](MASTERMIND_0_9_3_PLAN.md))**
- **Mastermind (`RadimHub.Mastermind`)** 0.9.2 → **0.10.0** (MINOR: spojení etap *Práce s velkou mapou* — živá osnova `Ctrl+Shift+O`, focus větve `Ctrl+Shift+B`, filtr témat `Ctrl+Shift+L`, přímý proklik odkazů s historií `← Zpět`, vyčlenění větve do nové mapy, 4×4 galerie motivů — a čtyř nových struktur **Rodokmen**, **Vennův diagram**, **Soustředné kruhy**, **Koláčový graf** se 17-položkovou galerií struktur, kontextovými sekcemi inspektoru, vykreslováním v minimapě a 4 novými šablonami celkem 24). Formát `.mmind` v8 → **v9** (v1–v8 se čtou beze změny, starší archiv s v9 obsahem je odmítnut) a výměnný JSON v2 → **v3** (v1/v2 se čtou dál).
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · [Mastermind 0.9.2](MASTERMIND_0_9_2_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.9.1 → **0.9.2** (PATCH/návazné vydání z rozdělení 0.9.x: bezpečný statický SVG parser a vektorový SkiaSharp renderer bez cizích knihoven, vlastní SVG ikony v `library.mmpack` i `.mmind`, statické SVG ilustrace na uzlech vykreslované skutečně vektorově v plátně, PDF i SVG exportu, vektorové značky na tématech místo `Segoe UI Symbol`). Formát `.mmind` v7 → **v8** (v1–v7 se čtou beze změny, v1–v7 se SVG daty je odmítnuto).
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**1. 1. 2027 · [Mastermind 0.9.1](MASTERMIND_0_9_1_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.9.0 → **0.9.1** (PATCH/návazné vydání z rozdělení 0.9.x: 8 nových továrních motivů celkem 16, 8 nových palet větví celkem 14, editor motivů s živým SkiaSharp náhledem a CRUD vlastních motivů, 4 nové šablony celkem 20 a doplněný filtr kategorií šablon). Formát `.mmind` v7, balíček stylů `.mmstyle.json` v1 ani katalog knihovny se nemění.
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**31. 12. 2026 · [Mastermind 0.9.0](MASTERMIND_0_9_0_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.8.0 → **0.9.0** (MINOR: šest nových diagramů — Vývojový, Procesní řada, Síť, SWOT, Matice priorit, Cyklus — 4skupinová galerie 13 struktur, 5 nových tvarů s 3×3 výběrem, vedení spojnic Přímá/Lomená/Oblouk s kotevními stranami a ručním úchytem, tažení spojnice z okrajů uzlu, mazání kroku se spojením sousedů, řazení sourozenců `Alt+šipky`, plovoucí lišta zarovnání a přichytávání k mřížce, 8 nových šablon a opakování zápisu knihovny při přechodném zámku). Formát `.mmind` v6 → **v7** (v1–v6 se čtou beze změny, 0.8.0 v7 neotevře) a výměnný JSON v1 → **v2** (v1 se čte dál).
- **Beze změny:** `RadimHub.Shell` (`1.4.0`), `RadimHub.Backup` (`2.3.0`), `RadimHub.Restore` (`1.1.1`) a všechny ostatní moduly i knihovny.

**31. 12. 2026 · [Memoir 0.4.0](MEMOIR_0_4_0_PLAN.md)**
- **Memoir (`RadimHub.Memoir`)** 0.3.0 → **0.4.0** (MINOR: obrázky, soubory v SQLite `managed/media/media.db`, odkazy, tabulky s výměnou z Excelu a rámečky; schéma `memoir.json` 3 a payload zálohy 3, zálohy z 0.1 až 0.3 čte dál, 0.3.0 novější data neotevře; automatické zálohy s Memoirem čekají na jedno Uložit nastavení).
- **Shell (`RadimHub.Shell`)** 1.3.0 → **1.4.0** (MINOR: nová součást Backup V2 „Memoir – obrázky a soubory“ v `HubComponents`, `V2Page`, `V2Live`, `DraftPage` a pravidlo společného výběru a režimu Nahradit v `RestorePage`).
- **Backup (`RadimHub.Backup`)** 2.2.0 → **2.3.0** (MINOR: zvýšení limitu JSON payloadu jedné součásti v Backup V2 z 1 MiB na 8 MiB a `InternalsVisibleTo` pro `RadimHub.Memoir`; zálohu s payloadem nad 1 MiB starší verze nepřečte).
- **Beze změny:** `RadimHub.Restore` (`1.1.1`, přidává jen `InternalsVisibleTo` pro `RadimHub.Memoir`) a všechny ostatní moduly i knihovny.

**31. 12. 2026 · [Harvester 0.2.1](HARVESTER_0_2_1_PLAN.md)**
- **Harvester (`RadimHub.Harvester`)** 0.2.0 → **0.2.1** (PATCH: vlastní prohlížeč z Windows přes `Microsoft.Web.WebView2` 1.0.4443.33 na pozadí s prázdným dočasným profilem pro weby odmítající běžný dotaz nebo vykreslované skriptem, poznámka „přes prohlížeč“, blokování místních adres a přibalené licence v `ThirdPartyNotices/WebView2`).
- **`RadimHub.ImageDownloading`** (bez čísla verze): pouze přidáno `InternalsVisibleTo` pro `RadimHub.Harvester` kvůli sdílení kontroly veřejných adres; chování knihovny se nemění.
- **Shell (`RadimHub.Shell`)** 1.3.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**31. 12. 2026 · [Harvester 0.2.0](HARVESTER_0_2_0_PLAN.md)**
- **Harvester (`RadimHub.Harvester`)** 0.1.0 → **0.2.0** (MINOR: platformy e-shopů Shoptet, WooCommerce, Upgates, PrestaShop jako ověřené a nově Webnode, Eshop-rychle, Webareal, OpenCart; nové značky AEG, Concept, Electrolux, Guzzanti, Kluge, Miele, Philco a Smeg; název značky nebo platformy u výsledku; opakování dotazu pod vlastním jménem a rozšířená kontrola webů).
- **`RadimHub.ImageDownloading`** (zatím bez čísla verze a changelogu): při přesměrování se obyčejná mezera za názvem serveru v hlavičce `Location` převádí na `%20` (kvůli obrázkům Smeg); ostatní bezpečnostní kontroly přesměrování zůstávají.
- **Shell (`RadimHub.Shell`)** 1.3.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**31. 12. 2026 · [Harvester 0.1.0](HARVESTER_0_1_0_PLAN.md)**
- **Harvester (`RadimHub.Harvester`)** **0.1.0** (první vydání modulu pro stahování produktových podkladů).
- **ImageProcessing (`RadimHub.ImageProcessing`)** 0.4.0 → **0.5.0** (MINOR: 16bitové PNG se převede na 8 bitů). Prism změnu přebírá bez vlastní nové verze.
- **Shell (`RadimHub.Shell`)** 1.2.0 → **1.3.0** (MINOR: aktivní modul Harvester místo neaktivní karty, jeho komponenta v Backup V2 a přibalený changelog). Ostatní moduly i knihovny zůstávají beze změny verze.

**30. 12. 2026 · [Heritage 1.8.0](HERITAGE_1_8_0_PLAN.md)**
- **Heritage (`RadimHub.Archivist`)** 1.7.0 → **1.8.0** (MINOR: Karty, Lístky a Seznam jako tabulka s řazením v záhlaví).
- **Archivist.Data (`RadimHub.Archivist.Data`)** 1.6.0 → **1.7.0** (MINOR: řazení podle názvu, města a období, uložená volba vzhledu). Formát katalogu, Backup V2 ani ostatní komponenty se nemění.

**30. 12. 2026 · [Scribe 0.2.0](SCRIBE_0_2_0_PLAN.md)**
- **Scribe (`RadimHub.PdfConverter`)** 0.1.0 → **0.2.0** (MINOR: tři režimy převodu, PNG a výběr stránek, nové rozložení okna). Schéma nastavení 1 → 2, profilů 1 → 2 a payload zálohy 1 → 2; data a zálohy z 0.1.0 čte dál, verze 0.1.0 novější data nepřečte.
- **PdfProcessing (`RadimHub.PdfProcessing`)** 0.1.0 → **0.2.0** (MINOR: skládání do PDF, vytažení obrázků, PNG a rozsah stránek). Ostatní komponenty se nemění.

**30. 12. 2026 · [Mastermind 0.8.0](MASTERMIND_0_8_0_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.7.2 → **0.8.0** (MINOR: export do SVG, export a import JSON, Markdownu a OPML, tisk s náhledem, ikony ze společného katalogu, opravy vzhledu). Výměnný JSON má vlastní verzi 1. Formát map, Backup V2 ani ostatní komponenty se nemění.

**30. 12. 2026 · [Heritage 1.7.0](HERITAGE_1_7_0_PLAN.md)**
- **Heritage (`RadimHub.Archivist`)** 1.6.0 → **1.7.0** (MINOR: dotaz po přetažení obrázků, založení vícestránkového dokumentu ze skenů, strany přímo v editoru).
- **Archivist.Data (`RadimHub.Archivist.Data`)** 1.5.0 → **1.6.0** (MINOR: `PageDraft`, koncept stran vícestránkového dokumentu). Formát katalogu, Backup V2 ani ostatní komponenty se nemění.

**28. 12. 2026 · [Heritage 1.6.0](HERITAGE_1_6_0_PLAN.md)**
- **Heritage (`RadimHub.Archivist`)** 1.5.0 → **1.6.0** (MINOR: nové rozložení editoru s velkým obrázkem, oddíl Místo s českým a německým názvem a popisem).
- **Archivist.Data (`RadimHub.Archivist.Data`)** 1.4.0 → **1.5.0** (MINOR: pole `location.germanLabel` a `location.description`, hledání, návrh názvu, hromadné úpravy a statistiky). Verze formátu katalogu, Backup V2 ani ostatní komponenty se nemění.

**27. 12. 2026 · [Cookbook 0.2.0](COOKBOOK_0_1_0_PLAN.md)**
- **Cookbook (`RadimHub.Cookbook`)** 0.1.0 → **0.2.0** (MINOR: 543 základních surovin s vlastní verzí seznamu, americké míry a zlomky, import receptů z CSV). Schéma databáze 1 → 2, převod při prvním otevření je jednosměrný; zálohy z 0.1.0 jdou obnovit. Ostatní komponenty se nemění.

**27. 12. 2026 · [Memoir 0.3.0](MEMOIR_0_3_0_PLAN.md)**
- **Memoir (`RadimHub.Memoir`)** 0.2.1 → **0.3.0** (MINOR: přidávání přímo ve stromu a prázdný Memoir, Hotové dolů a Začít znovu v checklistu, výběr více poznámek, zoom nástěnky). Formáty dat a záloh ani ostatní komponenty se nemění.

**27. 12. 2026 · [Cookbook 0.1.0](COOKBOOK_0_1_0_PLAN.md)**
- **Cookbook (`RadimHub.Cookbook`)** **0.1.0** (první vydání kuchařky; schéma databáze 1).
- **Shell (`RadimHub.Shell`)** 1.1.0 → **1.2.0** (MINOR: aktivní modul Cookbook místo neaktivní karty, jeho komponenta v Backup V2 a přibalený changelog). Backup a Restore jen zpřístupňují interní typy novému modulu, jejich verze se nemění. Ostatní moduly i knihovny zůstávají beze změny verze.

**27. 12. 2026 · [Singularity 1.1.0](SINGULARITY_1_1_0_PLAN.md)**
- **Singularity (`RadimHub.ArchiveTool`)** 1.0.1 → **1.1.0** (MINOR: nové rozložení s panelem nastavení a kartou výsledku, potvrzení před smazáním profilu, vlastní ikony). `RadimHub.ArchiveProcessing`, formáty profilů a záloh ani ostatní komponenty se nemění.

**26. 12. 2026 · [Memoir 0.2.1](MEMOIR_0_2_1_PLAN.md)**
- **Memoir (`RadimHub.Memoir`)** 0.2.0 → **0.2.1** (PATCH: Zpět v checklistu a na Domů, vkládání jen prostého textu, nadpis bez přepisu textu, nová poznámka v povolené ploše). Formáty dat a záloh ani ostatní komponenty se nemění.

**26. 12. 2026 · [Mastermind 0.7.2](MASTERMIND_0_7_0_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.7.1 → **0.7.2** (PATCH: rychlejší otevření modulu). Vzhled, formáty dat ani ostatní komponenty se nemění.

**26. 12. 2026 · [Mastermind 0.7.1](MASTERMIND_0_7_0_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.7.0 → **0.7.1** (PATCH: nabídky Mapa a Motiv na liště editoru ukazují celý svůj obsah). Formáty dat ani ostatní komponenty se nemění.

**26. 12. 2026 · [Mastermind 0.7.0](MASTERMIND_0_7_0_PLAN.md)**
- **Mastermind (`RadimHub.Mastermind`)** 0.6.2 → **0.7.0** (MINOR: více otevřených map, zotavení každé mapy zvlášť, knihovna se skupinami, štítky, archivem, košem a hledáním v obsahu; schéma katalogu 2, starší katalog se převede a jeho kopie zůstane v `library-before-0.7.0`). Formát `.mmind` v6 a verze dat zálohy 1 se nemění. Shell 1.1.0 a ostatní moduly i knihovny zůstávají beze změny verze.

**26. 12. 2026 · [Scribe 0.1.0](SCRIBE_0_1_0_PLAN.md)**
- **Scribe (`RadimHub.PdfConverter`)** **0.1.0** (první vydání modulu pro převod PDF na obrázky; schéma nastavení 1 a payload zálohy 1).
- **PdfProcessing (`RadimHub.PdfProcessing`)** **0.1.0** (první vydání knihovny nad PDFium).
- **Shell (`RadimHub.Shell`)** 1.0.1 → **1.1.0** (MINOR: aktivní modul Scribe místo neaktivní karty, jeho komponenta v Backup V2 a přibalené changelogy). Ostatní moduly i knihovny zůstávají beze změny verze.

**26. 12. 2026 · [Memoir 0.2.0](MEMOIR_0_2_0_PLAN.md)**
- **Memoir (`RadimHub.Memoir`)** 0.1.1 → **0.2.0** (MINOR: strom blok, téma, podstránka, režimy Stránka a Nástěnka, formátování, checklisty, Zpět/Znovu; schéma souboru 2 a payload zálohy 2, schéma i payload 1 se dál čtou). Uložený plán automatických záloh s Memoirem je nutné jednou znovu uložit. Ostatní moduly i knihovny zůstávají beze změny verze.

**26. 12. 2026 · [Společný katalog ikon (IK-B)](ICON_CATALOG_PLAN.md)**
- **Controls (`RadimHub.Controls`)** 0.6.0 → **0.7.0** (MINOR: nový veřejný `IconCatalog` se 151 ikonami a `CatalogIconRenderer`; stávající ovládací prvky beze změny). Žádný modul katalog zatím nepoužívá. Ostatní moduly i knihovny zůstávají beze změny verze.

**25. 12. 2026 · [Heritage 1.5.0](HERITAGE_1_5_0_PLAN.md)**
Nezávislá záloha galerie (`HER-142-01`) + Continuous Gallery Viewer:
- **Heritage (`RadimHub.Archivist`)** 1.4.1 → **1.5.0** (MINOR: nezávislá záloha a obnova galerie bez vazby na Backup V2, odstranění přepínače režimu a ručních katalogových záloh, read-only diagnostika stáří záloh, Continuous Gallery Viewer v `ImageViewerForm` a `MultiPageViewerDialog` s `Ctrl+šipkami` a pozadí přednačítáním).
- **Archivist.Data (`RadimHub.Archivist.Data`)** 1.3.1 → **1.4.0** (MINOR: R4 manifest `version: 2` s `catalogBackup: null` při zachování plné zpětné čitelnosti `version: 1`, `MediaBackup.PrepareIndependent`, `MediaConnection.CheckStandalone` / `ConnectStandalone`, `ICatalogBackupBridge.FindLatestArchiveAsync`, bezpečná migrace `mediaBackup.mode`).
- **Shell (`RadimHub.Shell`)** 1.0.0 → **1.0.1** (PATCH, schválená varianta A: odpojení `archivist.ArchiveCatalogs` v `ShellComposition.cs` a read-only `V2Live.FindLatestArchiveAsync` pro diagnostiku stáří; formát Backup V2 a ochrana připnutých R4 `v1` archivů beze změny).
- **Beze změny:** `RadimHub.Contracts` (`0.3.0`, `ModuleApi.Version = 1`) a všechny ostatní moduly i sdílené knihovny.

**25. 12. 2026 · [RadimNexus – Shell 1.0.0 (PLAT / RH-010)](PLATFORM_MODERNIZATION.md)**
Milník modernizace platformy (etapa 3: S-A1, S-A2, S-B1–B3, S-B-REVIEW-FIX, FINAL-A až FINAL-D; S-C a `PLAT-F10` odloženo `DEFER`):
- **Shell (`RadimHub.Shell`)** 0.15.1 → **1.0.0** (MAJOR milník: splněna všechna 4 kritéria Shell 1.0.0 – dvoufázové nedestruktivní ukončování všech 8 modulů a Memoiru, živý `TasksDialog`, nulové klidové překreslování stavové lišty, read-only Recovery diagnostika, ruční uvolnění starších automatických záloh `P-06` varianta B, okamžité vyřazení `ShellSettingsStore` při `RestoreOutcome.Committed`, konzistence „O aplikaci“ a `PlannedModules`).
- **Core (`RadimHub.Core`)** 0.7.0 → **0.8.0** (MINOR: atomická shutdown bariéra `TryEnterShutdown`/`AbortShutdownAdmission`/`IsStopping` a revizní čítač `Version` v `TaskService`).
- **Backup (`RadimHub.Backup`)** 2.1.0 → **2.2.0** (MINOR: `AutomaticBackups.ManualCleanup` nad stávajícím formátem Backup V2).
- **ImageProcessing (`RadimHub.ImageProcessing`)** 0.3.0 → **0.4.0** (MINOR: sdílený `ImageRuntime.EnsureInitialized()`, `NativeMaxDimension = 40 000`, `BMP3`/`HEIF` allowlist).
- **PATCH (`+0.0.1`) dotčených komponent:** `RadimHub.Restore` 1.1.0 → **1.1.1**, `RadimHub.Integration` 2.1.0 → **2.1.1**, `ImageConverter.Module` (Prism) 0.10.0 → **0.10.1**, `RadimHub.ArchiveTool` (Singularity) 1.0.0 → **1.0.1**, `RadimHub.Archivist.Data` 1.3.0 → **1.3.1**, `RadimHub.Archivist` (Heritage) 1.4.0 → **1.4.1**, `RadimHub.Mastermind` 0.6.1 → **0.6.2**, `RadimHub.XmlFeedExplorer` (Synapse) 0.7.1 → **0.7.2**, `RadimHub.Kalendar` (Calendar) 0.8.0 → **0.8.1**.
- **Beze změny (12 projektů):** `Contracts` 0.3.0 (`ModuleApi.Version = 1`), `Controls` 0.6.0, `Storage` 1.0.0, `Profiles` 1.1.0, `FileNaming` 1.1.0, `ImageDownloading` (bez `<Version>`), `ArchiveProcessing` 1.0.0, `XmlProcessing` 0.3.0, `XmlFeeds` 0.4.0, `XmlWorker` 0.4.0, `Rozcestnik` (Pathfinder) 1.17.1, `Memoir` 0.1.1.

**25. 12. 2026 · [Mastermind 0.6.1 – Graphics & Styles Review Fix (MM-GS-RF)](MASTERMIND_0_6_1_REVIEW_FIX.md)**
Mastermind (`RadimHub.Mastermind`) 0.6.0 → **0.6.1** (PATCH za opravy `MM-RV-01` až `MM-RV-06`: výchozí zachování lokálních výjimek při změně motivu, transakční kontejnery `icons.mmassets` a `templates.mmassets` v `managed/maps` kompatibilní s limitem 64 souborů Backup V2 i při 128 ikonách, bezeztrátovou migraci dědění u starších v1–v5 map, správu vlastních palet a presetů uzlů i vztahů, přímé aplikace `StyleOverride` pro smíšený výběr a doplněnou kvalifikaci). Shell 0.15.1, Heritage 1.4.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**25. 12. 2026 · [Mastermind 0.6.0 – Graphics & Styles (MM-GS)](MASTERMIND_0_6_0_PLAN.md)**
Mastermind (`RadimHub.Mastermind`) 0.5.0 → **0.6.0** (MINOR za knihovnu 48 vektorových ikon a import vlastních PNG ikon, 8 továrních motivů, 6 palet větví, 8 presetů uzlů a 3 presety vztahů, balíčky stylů `.mmstyle.json`, per-property dědění stylů `StyleResolver` napříč všemi strukturami, 8 továrních a vlastní šablony, nefokusovatelnou plovoucí paletu, schéma `.mmind` v6 a rozšíření modulového adaptéru Backup V2 o vlastní ikony a šablony). Shell 0.15.1 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**25. 12. 2026 · [Heritage 1.4.0](HERITAGE_1_4_0_PLAN.md)**
Heritage (`RadimHub.Archivist`) 1.3.0 → **1.4.0** (MINOR za vícestránkové dokumenty: Brožura, Leporelo, Kniha a Vícestránkový dokument, virtualizovaný editor stran/panelů, specializovaný prohlížeč s dvoustranou a rozvinutým pásem leporela, integraci do galerie, vyhledávání, statistik a diagnostiky), `RadimHub.Archivist.Data` 1.2.0 → **1.3.0** (MINOR za `DocumentStructure`, `PageRef`, autoritativní mutace struktury, rozšíření `RecordSchema`, `CatalogSearch` a `CatalogStats`). Shell 0.15.1 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**24. 12. 2026 · [Heritage 1.3.0](HERITAGE_1_3_0_PLAN.md)**
Heritage (`RadimHub.Archivist`) 1.2.1 → **1.3.0** (MINOR za tónování karet WANTED, odebrání obrázku v editoru a vyčištění prázdných obrazových vazeb v Diagnostice, a revizi zálohování médií R4 s automatickým napojením na Backup V2 Shellu), `RadimHub.Archivist.Data` 1.1.1 → **1.2.0** (MINOR za `ICatalogBackupBridge`, `CatalogBackupMatch`, `MediaBackup.PreparePending`/`CurrentFingerprint` a `MediaStatus.FindArchive`), Shell 0.15.0 → **0.15.1** (PATCH za implementaci `ICatalogBackupBridge` ve `V2Live` a připnutí spárovaných spravovaných archivů proti retenci). `RadimHub.Contracts` (`ModuleApi.Version = 1`), `RadimHub.Backup` a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**24. 12. 2026 · Heritage 1.2.1**
Heritage (`RadimHub.Archivist`) 1.2.0 → **1.2.1** (PATCH za filtry a výběrové spouštění v dialogu sjednocení názvů R3, navýšení limitů dekódování velkých skenů na 256 MiB / 300 MP / 40 000 px, obsazování děr v číselné řadě ID s ochranou souborů na disku, našeptávání zemí ISO 3166-1 v editoru a rozdělení klikacích zón karet v galerii), `RadimHub.Archivist.Data` 1.1.0 → **1.1.1** (PATCH za kompatibilní úpravy `ArchivistImageService`, `CatalogChanges` a `ImageRenamePlan.Subset`). Shell 0.15.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**21. 12. 2026 · [Heritage 1.2.0](HERITAGE_1_2_0_PLAN.md#vydání-heritage-120-21-12-2026)**
Heritage (`RadimHub.Archivist`) 1.1.0 → **1.2.0** (MINOR za prezentační detail záznamu, místa se zeměmi ISO 3166-1, dohledání přesunutých obrázků, přetažení v editoru a úpravy galerie a editoru), `RadimHub.Archivist.Data` 1.0.0 → **1.1.0** (MINOR za kompatibilní rozšíření: `CountryCatalog`, `countryCode` u míst, `MediaRelinkPlan`, `IMapTileCache`). Datová knihovna nemá vlastní changelog, její změny jsou v changelogu Heritage. Shell 0.15.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**20. 12. 2026 · [Heritage 1.0.0 (AR-09)](ARCHIVIST_AR09.md)**
Heritage (`RadimHub.Archivist` a jeho datová knihovna `RadimHub.Archivist.Data`, dříve Archivist) 0.0.0 → **1.0.0** (první produkční vydání), Shell 0.14.0 → **0.15.0** (MINOR za aktivní modul Heritage, jeho komponentu v Backup V2 a přibalený changelog; oprava názvu Singularity na stránce záloh), `RadimHub.Contracts` 0.2.0 → **0.3.0** (MINOR za `ITaskService.StartTracked` a typ `WorkResult`, `ModuleApi.Version` zůstává 1), `RadimHub.Core` 0.6.0 → **0.7.0** (MINOR, `TaskService` plní nové rozhraní a `WorkResult` přešel do Contracts). Backup 2.1.0 a Restore 1.1.0 přidávají pouze `InternalsVisibleTo`. Singularity 1.0.0, Mastermind 0.5.0 a všechny ostatní moduly i knihovny zůstávají beze změny verze.

**20. 12. 2026 · [Mastermind 0.5.0 – Node Content (MM-NC)](MASTERMIND_NODE_CONTENT.md)**
Mastermind 0.4.0 → **0.5.0** (MINOR za bohatý obsah uzlů: podtitulek, barevné štítky, stav, průběh `0–100 %`, vlastní datová pole, strukturované formátované poznámky bez WebView/HTML/RTF, interní odkazy, vložené přenosné přílohy s deduplikací a Backup V2, režimy zobrazení listu `Kompaktní`/`Standardní`/`Rozšířený`, schéma `.mmind` v5 a opravy `MM-NC-REVIEW-FIX`). Shell (`0.14.0`, obsahuje Singularity 1.0.0) a všechny ostatní moduly a knihovny zůstávají beze změny verze.

**20. 12. 2026 · [Singularity 1.0.0 (RH-048)](SINGULARITY_AT_C.md)**
Singularity (`RadimHub.ArchiveTool`) 0.0.0 → **1.0.0** (první produkční vydání nativního ZIP/ZIP64 modulu: Komprimovat, Rozbalit, Prohlížet, Ověřit, profily, Backup V2, průběžný žurnál zotavení v2, procedurální artwork), `RadimHub.ArchiveProcessing` → **1.0.0** (první produkční vydání UI-nezávislého ZIP/ZIP64 enginu), Shell 0.13.0 → **0.14.0** (MINOR za aktivní registraci modulu Singularity na Domů/navigaci, volitelnou komponentu Backup V2 `archive-tool` a přibalené changelogy). Všechny ostatní moduly a sdílené knihovny zůstávají beze změny verze.

**18. 12. 2026 · [Mastermind 0.3.0 – Graphic Objects (MM-GO)](MASTERMIND_GRAPHIC_OBJECTS.md)**
Mastermind 0.2.0 → **0.3.0** (MINOR za grafické objekty Boundary, Summary a Callout nad společnou vrstvou, rozšířené vztahové spojnice s popisky a šipkami, obdélníkový výběr více uzlů, systémovou schránku, klávesové zkratky `Ctrl+C/X/V/D` a `F1`, schéma `.mmind` v3 se zpětnou kompatibilitou v1/v2 a plnou podporu v PNG/PDF exportech i Backup V2). Shell (`0.13.0`) a všechny ostatní komponenty zůstávají beze změny verze.

**17. 12. 2026 · [Mastermind RH-081 (MM-UX)](MASTERMIND_MODERNIZATION.md)**
Mastermind 0.1.0 → **0.2.0** (MINOR za modernizaci pracovního prostředí: kompaktní Fluent lišta, kontextový inspektor s přímou editací obsahu a vztahů, nastavitelné sbalitelné panely s `workspace.json`, vizuální galerie struktur a motivů, bodová mřížka, lišta listů, inline vyhledávání, klávesová navigace, soustředěný režim a kompaktní optimalizace organizačního diagramu). Shell (`0.13.0`) a ostatní komponenty beze změny; formát `.mmind` a Backup V2 zůstávají plně kompatibilní.

**17. 12. 2026 · [Mastermind RH-065](MASTERMIND_RH065.md#stav-předání-mm-release--vydání-17-12-2026)**
Mastermind **0.1.0** (první vydání modulu včetně formátu `.mmind` a integrace Backup V2), Shell 0.12.1 → **0.13.0** (MINOR za přidání modulu Mastermind a jeho napojení na Backup V2). Ostatní komponenty beze změny; Backup 2.1.0 a Restore 1.1.0 přidávají pouze `InternalsVisibleTo` pro `RadimHub.Mastermind`.

**17. 12. 2026 · [CAL-EVT](CALENDAR_CAL_EVT.md)**
Calendar 0.6.2 → **0.7.0** (MINOR za editor, nové druhy událostí a kopírování týdne), Shell 0.12.0 → **0.12.1** (PATCH za přehled Domů). Ostatní komponenty beze změny. Schéma 3 Calendaru nemění formát kontejneru Backup V2.

Autoritativní MAJOR.MINOR.PATCH je Version v jednotlivých csproj.
Verze na kartách a v O aplikaci se čtou z assembly metadat, ne z duplicitních
UI konstant. Sloupec RH-066 uvádí verze v `main` od sloučení RadimNexusu 7. 12. 2026
([zdůvodnění](RADIMNEXUS.md#verzování)). Sloupec Prism IC uvádí verze schválené pro vydání modernizace Prismu
IC-B až IC-F 9. 12. 2026 ([PRISM_IC_RELEASE](PRISM_IC_RELEASE.md)); ostatní komponenty se nezměnily. Zobrazované
názvy modulů jsou od RH-066 Pathfinder, Prism, Synapse a Calendar; ID, assembly a datové složky se nemění.

| Komponenta | RH-066 RadimNexus (`main` od 7. 12. 2026) | Vydání Prism IC (9. 12. 2026) | Calendar RH-077 (11. 12. 2026) | CHANGELOG |
| --- | --- | --- | --- | --- |
| Shell | 0.6.0 | 0.6.0 | **0.6.1** | `src/RadimHub.Shell/CHANGELOG.md` |
| RadimHub.Core | 0.3.0 | 0.3.0 | 0.3.0 | `src/RadimHub.Core/CHANGELOG.md` |
| RadimHub.Contracts | 0.2.0 | 0.2.0 | 0.2.0 | `src/RadimHub.Contracts/CHANGELOG.md` (od RH-066) |
| RadimHub.Controls (sdílené ovládací prvky) | 0.2.0 | **0.3.0** | **0.4.0** | `src/Shared/Controls/CHANGELOG.md` |
| Rozcestník (Pathfinder) | 1.15.0 | 1.15.0 | 1.15.0 | `src/Modules/Rozcestnik/Rozcestnik.Module/CHANGELOG.md` |
| Image Converter (Prism) | 0.6.0 | **0.7.0** | 0.7.0 | `src/Modules/ImageConverter/ImageConverter.Module/CHANGELOG.md` |
| XML Feed Explorer (Synapse) | 0.7.0 | 0.7.0 | 0.7.0 | `src/Modules/XmlFeedExplorer/CHANGELOG.md` |
| Kalendář (Calendar) | 0.4.0 | 0.4.0 | **0.5.0** | `src/Modules/Kalendar/CHANGELOG.md` |
| RadimHub.ImageProcessing | 0.1.1 | **0.2.0** | 0.2.0 | `src/RadimHub.ImageProcessing/CHANGELOG.md` |
| RadimHub.FileNaming | bez `<Version>` (sestavení 1.0.0) | **1.1.0** | 1.1.0 | `src/RadimHub.FileNaming/CHANGELOG.md` (od vydání Prism IC) |
| RadimHub.ImageDownloading | bez `<Version>` (sestavení 1.0.0) | beze změny | beze změny | zatím nemá |
| RadimHub.XmlWorker | 0.4.0 | 0.4.0 | 0.4.0 | `src/RadimHub.XmlWorker/CHANGELOG.md` |
| RadimHub.XmlProcessing | 0.3.0 | 0.3.0 | 0.3.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.XmlFeeds | 0.4.0 | 0.4.0 | 0.4.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Storage | 1.0.0 | 1.0.0 | 1.0.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Profiles | 1.0.0 | **1.1.0** | 1.1.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Backup | 1.1.0 | **1.2.0** | 1.2.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Integration | 1.1.0 | 1.1.0 | 1.1.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Restore | 1.0.1 | 1.0.1 | 1.0.1 | vlastní `CHANGELOG.md` v projektu |

Knihovna RadimHub.ImageDownloading (zavedená pro správce obrázků XML Feed
Exploreru) zatím vlastnost `<Version>` ani CHANGELOG nemá; v modernizaci Prismu
se změnil jen její projektový soubor (`InternalsVisibleTo`). Doplní se při jejím
prvním schváleném vydání. RadimHub.FileNaming má explicitní verzi od vydání Prism IC.

Interní knihovny mají vlastní verze; jejich zavedení ani změna
nepřečíslují automaticky moduly, které je používají, ani Shell.
Modulové API zůstává 1. Katalog XML Feed Exploreru 0.6.0 má vlastní schéma v15,
oddělené od čísla verze modulu. Migrace katalogu v12 → v14 i v14 → v15 je jednosměrná.
Ochranná kopie před migrací v15 je v `Recovery\catalog-migration`, viz [provozní postupy](RECOVERY_OPERATIONS.md).

**Calendar RH-077 (CAL-S4, vydání schváleno 11. 12. 2026).** Calendar 0.4.0 → **0.5.0** (MINOR: časované události, podrobnosti, schéma `calendar.json` 2, payload zálohy 2,
rozdělená plocha Týden/Den), RadimHub.Controls 0.3.0 → **0.4.0** (MINOR: nová sdílená třída `RatioSplitContainer`,
stávající prvky beze změny) a Shell 0.6.0 → **0.6.1** (PATCH: čas událostí a rozlišení poznámek a událostí na domovské
kartě, registrace cíle obnovy `kalendar.workspace`). Ostatní komponenty se nemění. Čísla jsou zapsána v příslušných `.csproj` a changelogu ([zdůvodnění](CALENDAR_RH077.md#157-návrh-verzí)). Datové formáty Calendaru mají vlastní čísla
nezávislá na verzi modulu: `calendar.json` schéma 1 a 2 (2 až po první časované události nebo podrobnostech), payload
komponenty zálohy `kalendar` 2 (čte od 1), `workspace.json` 1.

Posouzení vydání na konci každé etapy upravuje [AGENTS.md](../AGENTS.md).
Změna modulu nezvyšuje automaticky verzi Shellu ani jiného modulu.
Moduly a Shell mají vlastní CHANGELOG.md. API kontraktu má oddělené celé číslo
ModuleApi.Version. Změna API vyžaduje kontrolu kompatibility všech modulů.

Původní samostatný Rozcestník 1.8.0 není verze integrovaného modulu.
Schéma Shell nastavení je 1. Datové formáty Prismu mají vlastní čísla nezávislá na verzi modulu (stav při vydání 0.7.0): pracovní
nastavení formát 2, payload profilu 2 (čte od 1), komponenta globální zálohy `imageconverter` payload 3 (čte od 1),
manifest knihovny podkladů 1, balíček profilu s podklady 1 a pracovní seznam `worklist.json` formát 3 (od IC-E6;
provozní data, není součástí standardní zálohy).
Budoucí modul definuje vlastní schéma odděleně od čísla své verze.

Etapa 1 zavedla integrovaný Rozcestník 1.9.0 se schématem 4,
odvozený od samostatné verze 1.8.0. Ostatní komponenty se automaticky nepřečíslují.
Shell 0.2.0 finalizuje schválený redesign prostředí bez změny API nebo datových schémat.
Rozcestník 1.10.0 přidává schválenou synchronizaci motivů při zachování schématu 4.
Rozcestník 1.11.0 finalizuje schválenou vizuální identitu: modulovou značku,
velký artwork, pozadí brand panelu a režimy Hero / Background / Compact nad
jediným geometrickým modelem. Původní tray ikona a veškeré datové a funkční
chování zůstávají zachované; samostatný Rozcestník se nepřečísluje.

---

## Pravidla kompatibility `RadimHub.Contracts` (PLAT-F07)

Knihovna `RadimHub.Contracts` (`src/RadimHub.Contracts/Modules.cs`) tvoří jediný veřejný kontrakt mezi Shellem/Core a všemi integrovanými moduly. Všechny moduly i Shell jsou sestavovány a vydávány v jednom repozitáři, ale hranice `Contracts` podléhá závazným pravidlům stability:

### 1. Stabilní povrch Module API v1 (`ModuleApi.Version = 1`)
Stabilní veřejný povrch tvoří:
- **Identita a životní cyklus:** `IModule` (`Info`, `Screen`, `Initialize(ModuleContext)`, `ApplyTheme(HubTheme)`, `ShutdownAsync(CancellationToken)`, `IDisposable`), `ModuleInfo`, `ModuleContext`, `ModuleApi.Version`, `ComponentVersion.Of(Type)`.
- **Volitelné rozšiřující kontrakty:** `IModuleActivationSource` (aktivace ze systémové oblasti / externího podnětu), `IModuleWorkspaceClose` (`PrepareCloseAsync`, `CloseAsync` pro zavírání záložky modulu bez ukončení instance).
- **Služba úloh na pozadí:** `ITaskService` (`Snapshot`, `Start`, `StartTracked` s defaultní implementací, `Cancel`), `WorkInfo`, `WorkResult`, `WorkState`.
- **Vzhled:** `HubTheme` (`Dark`, `Light`), `ThemeColors`.

### 2. Pravidla aditivních změn (v rámci API v1)
- **Povolené aditivní změny (`MINOR` verze `RadimHub.Contracts`, `ModuleApi.Version` zůstává `1`):**
  - Přidání nového volitelného rozhraní (např. `IModuleWorkspaceClose`), které stávající moduly nemusí implementovat.
  - Přidání nové metody na existující rozhraní **výhradně s výchozí (default interface) implementací** (jako `ITaskService.StartTracked`), která zachová plnou binární i zdrojovou kompatibilitu pro všechny implementátory.
  - Přidání nového samostatného veřejného datového typu (`record`/`enum`/helper), aniž se změní signatury stávajících typů.
- **Zakázané nekompatibilní změny bez zvýšení `ModuleApi.Version`:**
  - Odebrání, přejmenování nebo změna signatury jakékoli veřejné metody, vlastnosti, konstruktoru primárního `record`u nebo hodnoty `enum` (včetně přečíslování existujících hodnot `enum`).
  - Přidání povinného (bez defaultní implementace) člena do `IModule`, `ITaskService`, `IModuleActivationSource` nebo `IModuleWorkspaceClose`.
  - Změna sémantiky `ShutdownAsync` (vždy dostává `CancellationToken.None` pro bezpečný úklid), `Lifetime` tokenu nebo `WorkResult`.

### 3. Zdrojová a binární kompatibilita a verzování `RadimHub.Contracts`
- **PATCH** (`0.3.x`): oprava dokumentace, interní oprava v těle pomocné metody bez změny veřejného povrchu a bez změny chování volajících.
- **MINOR** (`0.x.0`, po stabilizaci `1.x.0`): výhradně zpětně kompatibilní aditivní rozšíření podle § 2; všechny stávající moduly se musí přeložit a fungovat bez úprav.
- **MAJOR** (`x.0.0` po 1.0): každá nekompatibilní změna veřejného kontraktu; vyžaduje současné zvýšení `ModuleApi.Version` a samostatné schválení uživatele.
- **Stabilizace `1.0.0`:** při vydání Shell 1.0.0 (25. 12. 2026) zůstaly `RadimHub.Contracts` na `0.3.0`, protože se kontrakt nezměnil. Přechod na `1.0.0` vyžaduje samostatné rozhodnutí.

### 4. Kdy zvýšit `ModuleApi.Version` a chování `ModuleHost` při neshodě
- `ModuleApi.Version` se zvyšuje (`1 → 2`) **pouze tehdy**, když se změní povinný kontrakt `IModule` nebo chování životního cyklu tak, že starší modul nelze bezpečně hostovat beze změny.
- Při registraci v `ModuleHost` (`src/RadimHub.Core/ModuleHost.cs`) hostitel ověřuje `module.Info.ApiVersion == ModuleApi.Version` pro každý registrovaný modul.
- **Fail-closed při neshodě:** pokud jakýkoli modul hlásí odlišnou hodnotu `ApiVersion`, konstruktor `ModuleHost` okamžitě vyvolá `InvalidOperationException("Nekompatibilní API modulu.")` a aplikaci s nekompatibilním modulem nespustí. Není dovoleno tiché přeskakování ani pokus o spuštění nekompatibilního modulu.
