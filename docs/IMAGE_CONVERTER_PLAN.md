# Image Converter 0.2.0 — realizační plán

Zadání je realizováno po schvalovaných fázích. První běh zahrnul plán a A;
po schválení uživatelem následovala B rozdělená na B1–B3. Stav a skutečné
výsledky uvádí [report B](IMAGE_ENGINE_PHASE_B.md). Uživatel schválil B a realizaci
C1–C3; implementaci a důkazy popisuje [report C](IMAGE_ENGINE_PHASE_C.md).
Po nezávislém review C1–C3 uživatel vyžádal ještě C4 před D. Připraven je
[technický návrh C4](IMAGE_CONVERTER_C4_PROPOSAL.md) byl schválen ve variantě A
na commitu `cbd18a05c8460b443ed4e881e025bbc6f7694b10`. Implementace a dostupné
ověření jsou v [reportu C4](IMAGE_ENGINE_PHASE_C4.md). C4d zůstává otevřená
pro skutečný vzdálený SMB server a výpadkové scénáře; produkční remote profil
není povolen. Na základu `1c1111d47db92519257891c3eca05f14e74ca347` uživatel
samostatně schválil lokální D1 i při otevřené C4d. Implementaci, skutečné
testy a omezení popisuje [report D1](IMAGE_CONVERTER_PHASE_D1.md).
Na commitu `775c5d0a60f2b82ddfd9dd642c353cf7c92e6c0e` uživatel schválil D1
a zahájení D2a–D2c (spuštění, průběh, výsledky, CSV a retry).
Realizaci a omezení popisuje [report D2](IMAGE_CONVERTER_PHASE_D2.md).
Nález nezávislého review k labelům stejně pojmenovaných kořenů řeší schválená
doplňující etapa [D2d](IMAGE_CONVERTER_PHASE_D2D.md); zahrnuje reprodukci před
opravou a návrh CSV politiky pro Excel, bez automatické změny hodnot.
Fáze E zůstává nezahájená a vyžaduje další schválení.
Uživatel schválil D2d v `4e67e41edde4c297c3232d7fbd5ce43d820f13e2` a samostatně
zadal redesign D3. Jeho rozsah, ověření a omezení popisuje
[report D3](IMAGE_CONVERTER_PHASE_D3.md); engine a datová pravidla se nemění.
Dokončení každé fáze znamená: sestavitelný projekt, skutečně provedené
testy, vlastní code review, technický report, samostatný commit na větvi
`feature/image-converter-0.2.0` a schválení uživatelem před další fází.
Žádný merge do `main` bez výslovného souhlasu.

## Výchozí stav ověřený 17. listopadu 2026

- Pracovní klon na tomto počítači: `D:\Projects\RadimHub` (původní zadání uvádí
  cestu jiného počítače `D:\GIT\RadimHub`).
- `git fetch origin`: `main` i `origin/main` odpovídaly commitu
  `97db00735d51c5389ed00b70dabe4941acd17333`; pracovní strom byl čistý.
- Windows x64, .NET SDK 10.0.402, WinForms runtime 10.0.13.
- Shell 0.2.0, Rozcestník 1.11.0, Core / Contracts / Image Converter 0.1.0.
- Solution nemá obrazovou knihovnu ani externí NuGet závislosti.
- `Directory.Build.props` všem projektům nastavuje `net10.0-windows` a WinForms.
  Nevizuální projekty musí obě nastavení explicitně přepsat, bez změny globálních
  pravidel pro stávající projekty.

## Zjištění z architektury

Prostudováno: `ARCHITECTURE.md`, `MODULE_DESIGN_GUIDELINES.md`, `DATA_STORAGE.md`,
`ROZCESTNIK_INTEGRATION.md`, `Modules.cs`, `TaskService.cs`, placeholder modulu,
solution a stávající testovací runner.

`IModule` API 1 již nabízí vše potřebné. `ITaskService.Start` přijímá asynchronní
operaci s tokenem a průběhem. Přepnutí modulu zachovává instanci. Shell čeká na
skutečný konec práce a cancellation callbacků; dvousekundový timeout nedovoluje
uvolnění dosud používaných zdrojů. Toto chování se nebude obcházet.

Nová knihovna je úzce vymezená výjimka z pravidla „modul odkazuje pouze na
Contracts“. Image Converter bude odkazovat na Contracts a ImageProcessing;
budoucí File Downloader a PDF Tools rovněž přímo na ImageProcessing. Knihovna
nebude odkazovat na Contracts, Core, Shell, moduly ani WinForms. Žádné obecné
refaktorování. Rozcestník, jeho schéma 4, osobní data, branding a schválený artwork
zůstávají mimo implementační rozsah.

## A — technický průzkum a ověření enginu

**Rozsah:** samostatný konzolový projekt `tests/RadimHub.ImageEngine.Probe`,
připnutý Magick.NET-Q8-x64, syntetické izolované fixture, skutečné dekódování
i enkódování, měření a návrh knihovny. Žádné produkční UI, dávková implementace
ani změna verzí. Testovací experiment nesmí být vydáván za produkční API.

**Kroky a akceptace:**

1. A1: načtení a zápis JPG, PNG, WebP, AVIF a všech 16 dvojic vstup/výstup;
   transparentnost včetně bílé kompozice do JPG, EXIF orientace, ICC transformace,
   profilovaný CMYK JPEG, resize, deklarované bezztrátové režimy. Ověřit rozměry,
   pixely / odchylky a metadata po opětovném dekódování.
2. A2: animace, 16bitová fixture zapsaná nezávisle na Q8, poškozené vstupy,
   neobvyklé rozměry, funkční resource limits, dvě paralelní operace, skutečné
   ukončení při zrušení. Popsat mezery detekce a nepřerušitelné části kodeků.
3. A3: .NET 10, nativní distribuce a licence/delegates, publikovaný výstup bez
   instalace ImageMagicku, orientační čas a paměť (včetně nativní paměti,
   odděleně od spravovaných alokací). Deterministický návratový kód testů,
   JSON report, přesné příkazy, kontroly původního řešení, vlastní review.
4. Závěr může obsahovat prokázaná omezení enginu; test musí očekávání poctivě
   ověřovat, nikoli omezení skrýt. Když zásadní požadavek nelze splnit, fázi
   neoznačit jako hotovou implementaci produktu a nepřecházet na jiný engine
   bez rozhodnutí uživatele.

**Výstup:** reprodukovatelný probe, výsledky a `IMAGE_ENGINE_PHASE_A.md`, návrh
architektury a doporučení k B. Gate: výslovné schválení A uživatelem.

## B — společná obrazová knihovna (až po schválení A)

**B1 — hranice API a preflight:** založit `src/RadimHub.ImageProcessing` jako
`net10.0`, `UseWindowsForms=false`, bez vazby na UI. Připnout ověřený balíček,
doplnit solution a přímou referenci pouze v Image Converteru. Navrhnout neměnné
options/results, strukturované chyby, file/stream vstup i výstup, vlastnictví
streamů, resource policy a lifetime. Header/preflight odmítá nepodporovaný formát,
animace, neschválenou vyšší bitovou hloubku, příliš velké obrazy a neplatné options.

**B2 — obrazové operace:** EXIF auto-orient před resize; profilovaný sRGB převod,
stanovený postup pro neprofilovaný CMYK; metadata včetně GPS; alfa a bílá kompozice;
JPEG quality, PNG komprese, WebP lossy/lossless, AVIF lossy. Všech sedm režimů
rozměrů; zákaz implicitního upscalingu a ořezu; validace konfliktů. Ořez téměř
bílých okrajů samostatně, default off, threshold a padding (250/2), ochrana
jednolitých obrazů. Token kontrolovat před/po nativních operacích a v podporovaných
progress callbacks, prostředky uvolnit až po skutečném návratu.

**B3 — ověření:** testy streamů včetně chyb a zrušení, přesné rozměry sedmi režimů,
průhledné hrany, barevné vzorky, metadata/GPS, ořez a validační chyby. Příklady
konfigurací produktová fotografie (JPG 90 / 1000 px / bílý ořez) a štítek
(JPG 80 / původní rozměry). PDF nepřijímat. Akceptace: všechny uvedené kontrakty
mají testy, žádná neohlášená degradace, žádná vazba na WinForms, čisté dispose.
Gate po společném commitu/reportu B; případné dílčí commity nenahrazují gate.

## C — dávkový engine (závisí na schválené B)

**C1 — fronta a plánování:** soubory/složky/volitelná rekurze, deduplikace,
samostatné identity cest, zachování struktury více kořenů, neměnný snímek dávky.
Definovat chování junction/symlink/hardlink a case-insensitive cest Windows;
nikdy nepřepsat žádný zdroj dávky ani při aliasu. Bezpečná jména a tři režimy
výstupů. Politiky skip/číslování/explicitní overwrite.

**C2 — provedení a publikace:** bounded fronta, default dva pracovníci, omezený
interní paralelismus enginu; žádné hromadné dekódování. Temp ve výstupním adresáři,
atomická publikace, závody kolizí, zachování původního cíle při chybě, úklid temp.
Start/Cancel, žádné pause/resume. Jedna sledovaná dávka přes ITaskService;
všechny podoperace se musí skutečně dokončit před návratem. Zrušení ukončí
přísun práce, zachová dokončené výsledky a přesně rozliší stavy položek.

**C3 — testy/akceptace:** tisíce cest bez nárůstu dekódovaných obrázků, duplicitní
názvy/kořeny, souběžné kolize, alias zdroje, odmítnutý zápis, nedostatek místa
(izolovaný testovací mechanismus), zrušení při dekódování/enkódování/zápisu,
ukončení přes TaskService a přepínání modulů. Žádné poškození zdrojů/cílů,
nedokončený výstup ani předčasné dispose. Gate C po reportu a commitu.

## C4 — kompatibilita úložišť (nejprve schválení návrhu)

UNC/mapované SMB zdroje, kvalifikace bezpečného no-replace výstupu na síti,
odmítnutí jen nepodporované operace a omezení zbytečné závislosti na TxF.
Součástí návrhu je posouzení Windows alternativ pro existing overwrite,
identit napříč úložišti a neurčitého výsledku po ztrátě odpovědi SMB serveru.
Konkrétní matice, rizika, rozsah souborů a skutečné integrační/regresní testy
jsou v [návrhu C4](IMAGE_CONVERTER_C4_PROPOSAL.md). Jde o návrh, ne implementaci
nebo tvrzení již ověřené podpory SMB. Gate: schválit návrh před implementací,
po realizaci vlastní report/review/commit/push, další schválení před D.

## D — WinForms UI (lokální D1 samostatně schválena, C4d zůstává otevřená)

**D1 — pracovní plocha:** vlastní sidebar přibližně 280 logických px, základní
options a summary; virtualizovaný seznam s tisíci položkami, sloupce zadání,
sort/filter, Ctrl/Shift/Ctrl+A, file/folder/drag-drop. Lazy preview s ochranou
proti opožděnému výsledku výběru a uvolněním bitmap. Zamknout změny složení
aktivní dávky, stav zachovat po navigaci.

**D2 — dialogy a dokončení:** pokročilá nastavení, neblokující průběh (zavření
neukončí dávku), kompaktní průběh, otevření cíle, filtr chyb, retry pouze chyb,
CSV UTF-8 se středníkem a korektním quotingem všech sloupců zadání.

**D3 — schválený redesign, identita a přístupnost:** respektovat
MODULE_DESIGN_GUIDELINES, jedinou geometrii Hero/Background/Compact a akcenty.
Sidebar 264 logických px obsahuje pouze formát, kvalitu a režim rozměrů;
ostatní původní volby jsou v překryvném pravém panelu s vlastním scrollem,
Escape / X a návratem focusu. Jediný model nastavení, bez kopírování hodnot.
Horní lišta Přidat / Spustit konverzi / Další, kontextové Zrušit, výstupní
řádek nad virtuálním seznamem, náhled vpravo s adaptací pod seznam při malé
šířce a integrovaný průběh až do skutečné Completion. Neměnit engine, D2d,
retry, CSV politiku, TaskService / lifetime, Shell ani verze.
Testy skutečných formulářů: oba motivy, 100/125/150/200 %, minimální okno,
resize, dlouhé cesty, Tab/klávesnice/accessible names, navigace, stav a lifetime.
Akceptace: použitelné UI bez blokování UI vlákna, skutečné screenshoty,
schválení UI uživatelem. Gate D po reportu a commitu.

## E — integrace a stabilizace

D3/D3b byly schváleny a E1 zahájena ze základu
`5cb241a34deeff4d8c3ce99241d332ea521c1bfb`. Výsledky, převzetí již provedených
testů na následný pokyn uživatele a otevřená rozhodnutí popisuje
[report E1](IMAGE_CONVERTER_PHASE_E1.md). E1 nemění verze ani produkční politiku.
E2, release a merge do main vyžadují samostatné schválení.

Po schválení E1 doplňuje [E1a](IMAGE_CONVERTER_PHASE_E1A.md) výchozí CSV
prefix guard a konkrétní distribuční podklady. Verze zůstává 0.1.0;
významná změna native backendu nebo distribučního modelu není schválena.

**Rozsah:** plná funkční matice B–D, zátěž stovek/tisíců izolovaných souborů,
velké obrazy, chybové cíle, souběh, cancel a řízené zavření aplikace během práce.
Porovnat výkon/paměť s A a upravit limity jen podle měření. Regrese Shellu,
Rozcestníku 1.11.0, schématu 4, motivů, tray/brandingu, TaskService a izolace dat.

**Akceptace a testy:** všechny relevantní konzolové a UI testy projdou; známé
mezery a ruční kontroly jsou výslovně popsány; CSV/retry/profily/metadata/kolize
mají skutečné funkční důkazy. Aktualizovat README, CHANGELOG modulu,
architekturu, verzování, roadmapu a uživatelský návod. Teprve po dokončení
funkcí a jejich schválení zvýšit Image Converter na 0.2.0; ostatní verze ponechat.
Finální report, commit a push, případný merge stále vyžaduje zvláštní souhlas.

## Trvalé hranice

Pouze JPG/PNG/WebP/AVIF, žádný Downloader/EPREL/PDF rendering/HEIC/RAW,
animované výstupy, AI, vodoznaky, pause/resume, historie dávek nebo dynamické
pluginy. Žádný PowerShell, force push, globální sidebar ani testy na osobních
fotografiích. Pořadí priorit: správnost dat → původní soubory → stabilita
a paměť → výkon → pohodlí.
