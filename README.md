# RadimHub (RadimNexus)

Osobní pracovní centrum pro Windows 11, C# / .NET 10 / WinForms.
Aplikace se zobrazuje jako **RadimNexus**; repozitář, projekty, `RadimHub.Shell.exe`,
ID modulů a datové složky si ponechávají [původní technické názvy](docs/RADIMNEXUS.md).
Úplná historie verzí je v souborech `CHANGELOG.md` jednotlivých komponent, významná vydání a pravidla
shrnuje [přehled verzování](docs/MODULE_VERSIONING.md);
zdrojem je vždy `<Version>` v příslušném `.csproj`.

| Komponenta | Technické ID | Verze | Popis |
| --- | --- | --- | --- |
| Shell | – | 1.6.1 | Domů, záložky modulů, příkazová paleta, nastavení, motivy, úlohy, zálohy a obnova |
| Pathfinder | `Rozcestnik` | 1.17.1 | Pracovní odkazy, skupiny a složky, schéma 4, původní `links.json` |
| Prism | `ImageConverter` | 0.10.1 | Dávková konverze a úpravy obrázků na Windows x64 |
| Synapse | `XmlFeedExplorer` | 0.7.2 | Knihovna XML feedů, prohlížeč, mapování, hledání, analytika a export |
| Calendar | `Kalendar` | 0.8.1 | Poznámky a události v týdenním, denním a měsíčním přehledu |
| Memoir | `Memoir` | 0.5.2 | Poznámkové bloky, stránky, obrázky, soubory, odkazy, tabulky, rámečky a lístky |
| Mastermind | `Mastermind` | 0.10.1 | Myšlenkové mapy, diagramy, rodokmeny a osnova |
| Singularity | `ArchiveTool` | 1.1.0 | Komprese, rozbalení, prohlížení a ověření archivů ZIP/ZIP64 |
| Heritage | `Archivist` | 1.8.0 | Katalog historických pohlednic a dokumentů |
| Scribe | `PdfConverter` | 0.4.0 | PDF na obrázky a text, skládání, úprava stránek, zmenšení PDF a vytažení obrázků |
| Cookbook | `Cookbook` | 0.2.0 | Recepty, suroviny a režim vaření |
| Harvester | `Harvester` | 0.4.0 | Stahování produktových obrázků, energetických štítků a infolistů podle tabulky |
| Arcade | `Arcade` | 0.6.0 | Minihry s vlastní verzí: Sudoku 0.4.0, Hledání min 0.1.0, 2048 0.1.0 a Pexeso 0.1.0 |

Karta AddressBook na Domů je zatím neaktivní, označená
„Připravujeme“. Další plány uvádí [roadmapa](docs/ROADMAP.md), veškerou dokumentaci
[centrální index](docs/INDEX.md).

Všechny moduly používají společnou vizuální identitu Hero / Background / Compact
a sdílené ovládací prvky z `src/Shared/Controls`.

## Moduly

**Pathfinder** (dříve Rozcestník) spravuje odkazy na soubory, složky a weby ve skupinách,
oblíbené a naposledy otevřené položky, ruční pořadí a hromadný přesun.
Po otevření karty používá původní osobní links.json; nejde o import kopie.
Před použitím čtěte [popis integrace](docs/ROZCESTNIK_INTEGRATION.md) včetně hranic souběhové ochrany.

**Prism** (dříve Image Converter) převádí JPG, PNG, WebP, AVIF, TIFF, BMP a statický GIF.
Nabízí volitelnou posloupnost úprav (rozměry, ořez, plátno, okraje, vložená grafika),
náhled skutečného výsledku, pojmenované profily, šablony názvů, cílovou velikost
souboru, import z URL a pracovní seznam, který přetrvá restart.
[Instalace a ovládání](docs/IMAGE_CONVERTER_USER_GUIDE.md) popisují práci s dávkou, kolizemi a CSV,
[vydání modernizace](docs/PRISM_IC_RELEASE.md) její rozsah.

**Synapse** (dříve XML Feed Explorer) spravuje XML feedy, jejich aktualizace a generace,
zobrazuje strom i zdroj, mapuje záznamy na sémantické schéma, indexuje
v SQLite FTS5 a nabízí hledání, analytiku a export. Analýza XML běží
v izolovaném procesu `RadimHub.XmlWorker`. Postup vývoje popisuje
[fázový plán](docs/XML_FEED_EXPLORER_PLAN.md). Od verze 0.6.0 používá katalog
schéma v15, které starší sestavení neotevře. Převod z v14 je jednosměrný
a předchází mu ověřená kopie v `%LOCALAPPDATA%\RadimHub\Recovery\catalog-migration`.
Před aktualizací ze starší verze přesto vytvořte ruční zálohu.

**Calendar** (dříve Kalendář) spojuje poznámky s časovanými, celodenními a vícedenními
událostmi. Zobrazuje týden vedle dne s hodinovou osou nebo celý měsíc, hledá
v názvech i podrobnostech a kopíruje týden. Data ukládá do jediného souboru `calendar.json`.
[Návod, zadání a stav](docs/KALENDAR.md)

**Memoir** ukládá poznámkové bloky, témata a podstránky s textem, checklisty,
obrázky, soubory, odkazy, tabulkami, rámečky a barevnými lístky, s formátováním,
hledáním a automatickým ukládáním. Připnuté poznámky lze zobrazit a upravovat
přímo na Domů. [Plán a vydání 0.4.0](docs/MEMOIR_0_4_0_PLAN.md)

**Mastermind** kreslí myšlenkové mapy a diagramy. V galerii je 17 struktur, od myšlenkové mapy
a stromu přes vývojový diagram, časovou osu, Ishikawu a síť po rodokmen, Vennův diagram
a koláčový graf. Uzly mohou nést štítky, průběh, poznámky, odkazy, obrázky a přílohy.
Velkou mapu lze upravovat jako osnovu, filtrovat, zobrazit z ní jen jednu větev nebo větev
vyčlenit do nové mapy. K dispozici je 16 motivů s editorem, 24 šablon a vlastní ikony PNG a SVG,
export do PNG, PDF a SVG, výměna přes JSON, Markdown a OPML a tisk s náhledem.
Najednou lze otevřít až 8 map, knihovna má skupiny, štítky, archiv, koš a hledání v obsahu.
Mapy ukládá ve formátu `.mmind`. [Zadání](docs/MASTERMIND_RH065.md),
[plán a vydání 0.10.0](docs/MASTERMIND_0_10_0_PLAN.md),
[změny 0.10.1](src/Modules/Mastermind/CHANGELOG.md)

**Singularity** komprimuje, rozbaluje, prohlíží a ověřuje archivy ZIP a ZIP64 (Store a Deflate)
nad vlastním enginem `src/RadimHub.ArchiveProcessing`. Čte z místních svazků včetně výměnných
disků, zapisuje pouze na místní pevný NTFS. [Vydání 1.0](docs/SINGULARITY_AT_C.md),
[nové rozložení 1.1](docs/SINGULARITY_1_1_0_PLAN.md)

**Heritage** (dříve Archivist) katalogizuje pohlednice, fotografie a dokumenty včetně
vícestránkových brožur, leporel a knih. Nabízí galerii, kolekce, seznam hledaných položek,
statistiky, mapu a tisk. Původní obrázky zůstávají ve složce uživatele a zálohují
se samostatně přímo v Heritage. [Plán a vydání 1.6](docs/HERITAGE_1_6_0_PLAN.md)

**Scribe** převádí stránky PDF na obrázky JPEG nebo PNG a text PDF do souboru `.txt`, skládá
obrázky a PDF do jednoho PDF, vytahuje vložené obrázky a zmenšuje PDF pro e-mail, čtení nebo tisk.
V editoru stránek lze stránky přesouvat, otáčet, odebírat a vytáhnout a PDF rozdělit.
PDF chráněné známým heslem otevře a uloží bez hesla, heslo na disk neukládá. Text ze skenů nerozpozná.
Má vestavěný profil Energetické štítky (200 DPI, kvalita 90) a vlastní profily.
Zdrojové soubory nemění. [Plán a vydání 0.2 až 0.4](docs/SCRIBE_0_2_0_PLAN.md)

**Cookbook** je osobní kuchařka: recepty s fotografiemi, kolekce, přepočet porcí, databáze
surovin s nutričními hodnotami a režim vaření krok za krokem. Všechno včetně fotografií je
v jednom souboru, který zahrnuje i záloha. [Plán a vydání](docs/COOKBOOK_0_1_0_PLAN.md)

**Arcade** je sekce miniher se čtyřmi hrami: **Sudoku** (4 obtížnosti s jediným řešením,
denní výzva, poznámky tužkou), **Hledání min** (Začátečník 9×9, Pokročilý 16×16, Expert 24×16,
bezpečný první klik, vlaječky a chord-click), **2048** (mřížky 4×4 a 5×5, krok Zpět, nekonečný
režim) a **Pexeso** (4×4, 6×4 a 6×6 se 4 sadami vektorových ikon a combo sérií). Všechny hry
sdílejí 4 přepínatelná témata stolu, plynulé 60 FPS animace, ovládání myší i klávesnicí,
nápovědu, statistiky, automatické ukládání rozehrané partie a podporu zálohy Backup V2.
Jednotlivé hry mají vlastní verze nezávislé na Arcade.
[Změny Arcade](src/Modules/Arcade/CHANGELOG.md),
[Sudoku](src/Modules/Arcade/Games/Sudoku/CHANGELOG.md),
[Hledání min](src/Modules/Arcade/Games/Minesweeper/CHANGELOG.md),
[2048](src/Modules/Arcade/Games/Game2048/CHANGELOG.md),
[Pexeso](src/Modules/Arcade/Games/Memory/CHANGELOG.md)

## Data, zálohy a obnova
Data jsou ve výchozím stavu v `%LOCALAPPDATA%\RadimHub`, pouze Pathfinder používá původní
`%LOCALAPPDATA%\Rozcestnik`. Umístění a formáty popisuje [vlastnictví dat](docs/DATA_STORAGE.md).
Zálohy ve formátu `.rhbackup` a obnovu najdete v Nastavení › Zálohování a údržba;
automatické zálohy je potřeba zapnout. Zálohy neobsahují zdrojové a převedené obrázky
Prismu, PDF a obrázky Scribe, archivy Singularity, externí soubory `.mmind` ani původní obrázky Heritage.
Data Synapse zahrnuje jen ruční záloha. Potíže řeší [provozní postupy](docs/RECOVERY_OPERATIONS.md).

## Spuštění
Vyžaduje Windows a .NET 10 SDK:
```cmd
dotnet build RadimHub.slnx --configuration Release
dotnet run --project src/RadimHub.Shell --configuration Release
```
Pro místní testování se celé sestavení Release pro Windows x64 publikuje do
`artifacts/current/` a spouští se `artifacts/current/RadimHub.Shell.exe`
(viz [AGENTS.md](AGENTS.md)). Adresář `artifacts/` Git nepřenáší, na jiném
počítači je potřeba sestavení publikovat znovu.
Pro přenos na jiný počítač použijte celý výstup včetně podsložky `XmlWorker`,
nikoli pouze EXE.

## Společný obrazový engine

`src/RadimHub.ImageProcessing` obsahuje samostatnou knihovnu 0.5.1 pro
8bitové JPG/PNG/WebP/AVIF/TIFF/BMP a statický GIF (16bitové PNG převede na 8 bitů) a dávkový engine s bounded frontou.
Prism ho eviduje přes TaskService, zabezpečenou inicializaci ImageMagicku sdílí
také Heritage a Synapse. Výchozí stropy konverze jsou 1 GiB vstupu, 2 GiB výstupu, 250 Mpx
a 32 768 px na stranu (WebP 16 383 px); skutečné maximum závisí na volné paměti a disku.
Knihovna je bez WinForms; native engine vyžaduje Windows x64.
Dávkové file API podporuje místní NTFS. Explicitní overwrite potřebuje
TxF pouze pro nahrazení již existujícího místního cíle. Nové cíle fungují bez
transakce; default nepřepisuje. [C4](docs/IMAGE_ENGINE_PHASE_C4.md) zatím nemá
dokončenou vzdálenou SMB kvalifikaci; produkční remote profil zůstává uzavřený.

```cmd
tests\RadimHub.ImageBatch.Tests\run-phase-c.cmd
```

[API a omezení](src/RadimHub.ImageProcessing/README.md),
[report B](docs/IMAGE_ENGINE_PHASE_B.md),
[report C a bezpečnostní důkazy](docs/IMAGE_ENGINE_PHASE_C.md),
[distribuce a LGPL zdrojový doprovod](docs/IMAGE_PROCESSING_DISTRIBUTION.md).
Před přenosem použít popsaný win-x64 publish se všemi notices a odpovídajícím
zdrojovým doprovodem; nepřenášet pouze EXE nebo libovolný AnyCPU build adresář.

## Testy
Bez externích testovacích balíčků, nenulový návratový kód při selhání:
```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release
dotnet run --project tests/RadimHub.Tests --configuration Release -- --ui
```
Druhý běh vyžaduje interaktivní Windows relaci a krátce otevírá skutečné formuláře.
Každý test má vlastní dočasný kořen dat. Uživatelská data RadimHubu ani Pathfinderu nemění.
Testy zahrnují schéma 4 a odmítnutí migrací, izolovaný singleton
ve dvou procesech, původní sidebar a dialog skupin, odkazy, režimy a přepínání modulů.
Systémové tray a hotkey efekty jsou v testovacích instancích vypnuté.
Výjimkou jsou izolované tray regresní scénáře, které krátce zobrazí testovací ikonu.
Moduly a knihovny mají v `tests/` také vlastní testovací projekty.
Převzaté testy a opravy po review popisuje `docs/ROZCESTNIK_REVIEW_TESTS.md`.
Nové komponenty Shellu, responzivní rozložení a skutečné screenshoty obou motivů
popisuje [dokumentace UI](docs/SHELL_UI_UX.md).
Synchronizaci vzhledu Pathfinderu a její ověření popisuje
[sladění modulu se Shellem](docs/ROZCESTNIK_UI_ALIGNMENT.md).
Jednotnou identitu karty a pracovního prostředí upravuje závazný
[designový standard modulů](docs/MODULE_DESIGN_GUIDELINES.md).
Konkrétní implementaci a screenshoty popisuje
[sjednocení identity Pathfinderu](docs/MODULE_VISUAL_IDENTITY.md).

## Ovládání
Aplikace začíná na obrazovce Domů s kartami modulů. Kliknutí otevře modul v celé pracovní
ploše jako záložku. Domů vrací nabídku bez zahození stavu, zavření záložky rozpracovanou
práci uloží, nebo ho modul odmítne. Ctrl+Tab a Ctrl+Shift+Tab procházejí záložky,
Ctrl+1 až Ctrl+9 je vybírají (Ctrl+1 je Domů) a Ctrl+W zavře aktivní.
Ctrl+Alt+mezerník vyvolá Pathfinder.

Nastavení mění motiv, rozložení Domů, chování okna a systémové oblasti a zálohování;
geometrie okna se ukládá při ukončení. O aplikaci ukazuje verze modulů
a systémových součástí a historii změn. Běžící úlohy zobrazuje přehled Stav a úlohy RadimNexusu.

Prism přijímá místní soubory a složky také přetažením a zdrojové soubory
při konverzi nemění. Zrušení dávky čeká na skutečný konec práce. Chybné položky lze filtrovat
a vybrané opakovat s aktuálním nastavením. CSV používá UTF-8, středník a pouze nový
soubor; export odmítne celý report při známých rizikových prefixech.
Nejde o záruku všech tabulkových aplikací. Neurčitá publikace vyžaduje
ruční ověření; UI ji automaticky neopakuje. Podrobnosti uvádí
[návod](docs/IMAGE_CONVERTER_USER_GUIDE.md), podmínky veřejné distribuce
[distribuční rozhodnutí](docs/IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md).

Struktura: `src/RadimHub.Shell`, `src/RadimHub.Core`, `src/RadimHub.Contracts`,
`src/Shared/{Controls,VisualIdentity}`,
`src/Modules/{Rozcestnik,ImageConverter,XmlFeedExplorer,Kalendar,Memoir,Mastermind,ArchiveTool,Archivist,PdfConverter,Cookbook,Harvester,Arcade}`,
úložiště, profily a zálohy `src/RadimHub.{Storage,Profiles,Backup,Restore,Integration}`,
knihovny `src/RadimHub.{ImageProcessing,ImageDownloading,FileNaming,XmlProcessing,XmlFeeds,ArchiveProcessing,PdfProcessing}`,
izolovaný proces `src/RadimHub.XmlWorker`, testy v `tests/`, dále `docs`, `tools`, `migration` a `assets`.
Viz dokumentace architektury, verzování, úložiště a roadmapy v `docs`.
