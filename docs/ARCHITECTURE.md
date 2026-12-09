# Architektura

Shell registruje Rozcestník, Image Converter, XML Feed Explorer a Kalendář explicitně. Image Converter D3b
vlastní pracovní seznam a nastavení, spouští dávky v RadimHub.ImageProcessing
a přes TaskService sleduje průběh, zrušení a dokončení. ImageProcessing volá
Magick.NET-Q8-x64 15.1.0 a načítá samostatnou nativní DLL. Konkrétní win-x64
balení popisuje [E2](IMAGE_CONVERTER_PHASE_E2.md).

## Zobrazovaná identita (RH-066)

Uživatel vidí aplikaci jako **RadimNexus** a moduly jako Pathfinder (`Rozcestnik`), Prism (`ImageConverter`),
Synapse (`XmlFeedExplorer`) a Calendar (`Kalendar`). Zobrazovaný název modulu je výhradně `ModuleInfo.Name`;
název aplikace v Shellu je `BrandingAssets.ProductName`. Projekty, assemblies, namespaces, ID modulů a komponent
záloh, datové adresáře a EXE si ponechávají technický název RadimHub. Budoucí schválené moduly (Scribe, Singularity,
AddressBook, Mastermind) jsou jen prezentační placeholdery `PlannedModules` v Shellu, mimo `ModuleHost` a registr
komponent. Podrobnosti v [RadimNexus](RADIMNEXUS.md).

## Projektové závislosti (stav po RH-050)

Tabulka odpovídá skutečným `ProjectReference` v `src/`.

| Projekt | Odkazuje na |
|---|---|
| Shell | Contracts, Controls, Core, Profiles, Backup, Restore, Integration, ImageDownloading, moduly Rozcestník, Image Converter, XML Feed Explorer a Kalendář. XmlWorker jen jako sestavovací reference bez assembly. |
| Integration | Core, Profiles, Restore |
| Core | Contracts, Storage |
| Restore | Storage, Backup |
| Backup | Storage |
| Profiles | Storage |
| Storage, Contracts, Controls, FileNaming, ImageProcessing, XmlProcessing | žádné projekty RadimHubu |
| Image Converter | Contracts, Controls, ImageProcessing, Storage, Profiles, Restore |
| XML Feed Explorer | Contracts, Controls, XmlFeeds, ImageDownloading, Backup, Restore |
| Kalendář | Contracts, Controls, Storage, Backup, Restore |
| Rozcestník | Contracts, Controls, Storage, Backup, Restore |
| XmlFeeds | XmlProcessing |
| ImageDownloading | ImageProcessing, FileNaming |
| XmlWorker | XmlProcessing |

Pravidla hranic:

- Moduly neodkazují na Shell, Core, Integration ani na jiný modul.
- Sdílené knihovny RH-050 (Storage, Profiles, Backup, Restore) jsou bez WinForms a moduly je smějí používat přímo. Integration skládá životní cyklus obnovy a smí ji používat jen Shell.
- Restore odkazuje na Backup kvůli formátu zálohy. Backup Restore nezná.
- ImageProcessing je samostatná net10.0 knihovna bez WinForms a bez závislosti na Contracts, Core, Shellu a modulech. Podrobnosti: [obrazový engine](IMAGE_PROCESSING_ARCHITECTURE.md).
- Image Converter volá Magick.NET-Q8-x64 15.1.0 přes ImageProcessing, XML Feed Explorer stahuje obrázky přes ImageDownloading.

XML Feed Explorer používá XmlFeeds. XmlFeeds používá XmlProcessing a spouští izolovaný XmlWorker přes schválený
WorkerClient. Shell zahrne do výstupu worker s vlastním běhovým prostředím win-x64 přes sestavovací referenci. Pro host
i worker se použije tentýž projekt XmlProcessing. Modul inicializuje katalog a plánovač při prvním zobrazení přes
TaskService a čeká na StopAsync ve svém ShutdownAsync. Zápisy všech modulů v produkčním Shellu procházejí sdílenou
branou obnovy (`RecoveryLifecycle.EnterWriter`). Provozní postupy obnovy popisuje [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md).

Kalendář používá Contracts, Controls, zdrojově sdílené VisualIdentity a úzké knihovny
bez WinForms Storage, Backup a Restore (bezpečné úložiště, záloha a obnova RH-050).
Nespouští úlohy ani další procesy. Data (`Data/`) jsou neměnný dokument
s bezpečným úložištěm a nezávisí na WinForms. UI (`UI/`) nad nimi drží jediný
editor zápisu (`NoteEditor`, úplný `NoteDraft`); od RH-077 CAL-S3 ho hostí buď řádek dne v týdnu (rychlý zápis
bez času), nebo formulář v panelu dne (události s časem) a přesun mezi hostiteli koncept nekopíruje ani neukládá. `ShutdownAsync` uloží rozepsaný text, nebo nabídne jeho kopii
a skončí bez výjimky až po odpovědi uživatele. Podrobnosti: [Kalendář](KALENDAR.md).
[Integrace F1](XML_FEED_EXPLORER_PHASE_F1.md)

## Moduly a životní cyklus

IModule poskytuje ModuleInfo (ID, název, popis, textová ikona, verze a API),
UserControl Screen, Initialize(ModuleContext), ApplyTheme, ShutdownAsync a Dispose.
ModuleContext nabízí oddělenou datovou cestu, ITaskService a token životnosti.
API je nyní 1; nekompatibilní registraci host odmítá. Nejde o dynamické pluginy.

ModuleHost inicializuje modul při prvním otevření a uchovává stejnou instanci modulu po celou dobu běhu aplikace.
Domů pouze skryje modul; přepínání neruší úlohy. Téma dostanou i později otevřené moduly.

Záložky otevřených modulů (RN-02.1): záložka vzniká s otevřením modulu a odpovídá otevřenému pracovnímu kontextu
v `ModuleHost` (`IsOpen`). Zavření záložky volá `ModuleHost.CloseAsync`. Ten zavření odmítne, když modul
v `TaskService` provádí úlohu (úlohy se nikdy neruší), a u modulu s volitelným kontraktem `IModuleWorkspaceClose`
nejdřív zavolá `PrepareCloseAsync` (vlastní ochrana neuložené práce, odmítnutí nic nemění). Potom zavolá `CloseAsync`,
který ukončí práci obrazovky a uvolní ji; další `Initialize` otevře nový kontext. Modul bez kontraktu si obrazovku
ponechá. Selže-li `PrepareCloseAsync`, kontext zůstává; selže-li `CloseAsync`, host kontext označí jako nedostupný
(`IsFaulted`), záložka zmizí a `Open` modul do restartu odmítne. Souběžné požadavky na zavření téhož modulu Shell
spojí do jednoho. Instance modulu a sdílené služby se zavřením záložky nekončí. Při ukončení aplikace host nejdřív počká na
rozpracovaná zavření a `ShutdownAsync` dostane každý modul otevřený aspoň jednou. Pořadí záložek se neukládá.

Header Shellu (`HubHeader`, RN-02, záložky RN-02.1) má vlevo logo, Domů a záložky otevřených modulů, uprostřed volnou
plochu `CommandArea` pro kontext a budoucí příkazovou paletu RH-017 a vpravo systémové akce Přehled úloh, Nastavení
a O aplikaci. Záložky pouze vyvolají `ModuleRequested`; otevření prochází stejnou cestou `MainForm.OpenModule` jako
karty domovské obrazovky, včetně opuštění nastavení přes jeho kontrolu neuložených změn. Placeholdery budoucích modulů
v navigaci nejsou. Přehled úloh otevírá stejný dialog jako tlačítko stavové lišty.

Domovská obrazovka (`HubHome`, RN-03 Command Center) skládá úvod, hodiny `HubClock`, karty registrovaných modulů
(`ModuleCard`) a placeholdery. Sloupce, velikosti písma, hodin a karet určuje čistá funkce `HubHome.LayoutFor`
z logické plochy (RN-03.1). Od rozšíření RN-03.1 má Domů čtyři režimy (`HomeLayoutKind`: Classic Grid, Dashboard
Workspace, Application Dock, Editorial Workspace) nad jednou sadou prvků; režim mění jen jejich prezentaci a umístění,
nic nevytváří ani neuvolňuje. Volba je klíč `homeLayout` v nastavení Shellu. Přehled `HomeDashboard` čte jedna vrstva
`HomeDashboardData`: stav a úlohy ze snímku, který `MainForm` už skládá pro stavovou lištu, poznámky čistým čtením
`CalendarTransfer.Read` bez inicializace Calendaru (od RH-077 CAL-S3 s časem událostí, pořadí podle `CalendarQueries.Upcoming`) a stav automatických záloh z `BackupScheduleStore`,
`AutomaticBackups.LastSuccess` a události plánovače. Čte se mimo UI vlákno, jen na viditelném Domů a podle událostí,
bez vlastního časovače. Navazující čtení se po deaktivaci Domů nespustí (RN-04 P2-01), běžící doběhne, po `Stop`
se výsledek zahodí; neaktuální data přehled ukazuje s absolutními daty. Souhrn Synapse a oblíbené odkazy Pathfinderu
přehled nečte, protože k nim není bezpečné rozhraní bez inicializace modulu. Hodiny čtou čas přes `TimeProvider` a jmeniny a ISO týden z čistých
statických typů `CzechNameDays` a `IsoWeek` v `RadimHub.Modules.Kalendar.Data`; Shell na projekt Kalendáře odkazoval už
dřív, hodiny modul neotevírají ani neinicializují a nespouštějí úlohy. Jejich WinForms timer běží jen na viditelné
domovské obrazovce v neminimalizovaném okně a odběr `SystemEvents` (změna času a pásma, probuzení) končí se zrušením
handle. Popis i verze karty pocházejí výhradně z `ModuleInfo` modulu.
UI je ovládáno pouze z UI vlákna. Pracovní úlohy nesmějí přímo měnit WinForms kontroly.

Při ukončení Shell zastaví příjem nových úloh a čeká nejvýše dvě sekundy na jejich
skutečné dokončení včetně cancellation callbacků. Teprve potom požádá moduly o cleanup
s dvousekundovým limitem. StopAsync a ShutdownAsync vracejí bool: true znamená dokončení,
false znamená, že vlastněné prostředky zatím nelze uvolnit.

Limit omezuje pouze čekání Shellu (WaitAsync), nikoli dobu samotného cleanupu.
ShutdownAsync modulů dostává CancellationToken.None. Token životnosti běžné práce
z ModuleContext se ruší samostatně; cleanup už provádí bezpečné dokončení a uvolnění
a timeout ho nesmí přerušit. Host uchovává jeden původní Task i po timeoutu a další
zavření na něj znovu čeká. Žádný nový cleanup ani inicializace se tím nespouští.

ShutdownError rozlišuje čekání bez chyby od skutečného selhání. Vlastní
OperationCanceledException modulu znamená přerušený cleanup, jiná výjimka selhání;
i TimeoutException vyhozená modulem je skutečná chyba, nikoli vypršení čekání Shellu.
Chyba obsahuje název modulu a důvod; Shell ji zobrazuje ve stavovém panelu s plným
textem v tooltipu. Neúspěšný/canceled Task nikdy nesplní CanDispose a automaticky
se nerestartuje. Stejně se hlásí selhání callbacků tokenu životnosti modulů.
Stavový panel po timeoutu sleduje i pozdější chybu bez dalšího kliknutí na zavření.
Po úspěšném dokončení se závěrečné Close zařadí do UI fronty, aby nekolidovalo
s právě zpracovávanou, původně zrušenou událostí FormClosing.
Požadavek na zavření doručený během čekání se zapamatuje a po dokončení aktuální
události se jednou zopakuje; neztratí se kvůli ochraně proti souběžnému FormClosing.

UI regresní testy chybového cleanupu používají izolované testovací procesy. Po
ověření zachování prostředků se testovací proces normálně vrátí z Main; neobchází
ochrany Dispose, nevolá Kill ani násilné ukončení skutečné aplikace.

Pokud práce nebo cleanup v limitu nedoběhne, Shell zavření vetuje. Okno i moduly zůstávají
živé, pracovní plocha a navigace jsou zablokované a stavový panel doporučí zopakovat
zavření. Ani po timeoutu se neuvolňují ovládací prvky, na které může kód ještě odkazovat.
Další zavření znovu čeká na stejnou práci; cleanup modulů se nespouští podruhé.
Přímé Dispose před dosažením bezpečného stavu vyvolá InvalidOperationException;
vlastník musí nejprve použít řízené Close/ShutdownAsync. Dispose je idempotentní po úspěšném
ukončení. Host nevolá Dispose modulů, dokud existuje evidovaná práce nebo neukončený cleanup.

ShutdownAsync musí rychle vrátit Task a UI cleanup dělat na svém UI vlákně. Synchronně
blokující implementaci, samostatná neevidovaná vlákna, async void callbacky nebo práci
odloženou mimo vrácený Task nelze bezpečně izolovat v jednom procesu. Každá operace musí
vrátit Task představující celou dobu používání prostředků modulu. Všechny takové operace
musí být evidované přes TaskService nebo dokončené vráceným ShutdownAsync. Bez spolupráce
modulu nelze zároveň zaručit rychlý odchod a bezpečné uvolnění. Trvale nekooperační nebo
chybující cleanup může vyžadovat zásah uživatele mimo aplikaci; automatické násilné ukončení
procesu se nepoužívá. Placeholder úlohy kooperují přes Task.Delay.

CancellationTokenSource.CancelAsync se vyvolává mimo zámek TaskService; cizí callback
tak nemůže službu blokovat držením jejího zámku. Jedna žádost o zrušení rezervuje CTS
proti Dispose, další žádosti jsou idempotentní. CTS se uvolní až po dokončení operace
i cancellation callbacků. Chyby callbacků jsou zachyceny do WorkInfo.Error a stavu Failed.
Timeout čekání na callback nepředstírá jeho dokončení. IsQuiescent zahrnuje fyzické
dokončení práce a callbacků, nikoli pouze zobrazovaný stav úlohy.

Shell přebarvuje pouze vlastní hlavičku, patičku a domovskou obrazovku. V pracovní
ploše nesestupuje do UserControl modulů. Vzhled modulů spravuje výhradně jejich ApplyTheme,
takže vlastní palety, hover stavy a interní navigace zůstávají v jejich vlastnictví.

TaskService eviduje ID, vlastníka, stav, průběh a chybu. Pracuje pod zámkem a uchovává
omezenou historii dokončených úloh. Stavový panel čte snapshot přes UI timer.
Chyba úlohy se stane stavem Failed a oznámením, nikoli nepozorovanou výjimkou.

Nový modul:
1. Přidat samostatný projekt a referenci na Contracts; obrazové moduly mohou
   přímo použít schválenou společnou ImageProcessing knihovnu.
2. Implementovat IModule s unikátním bezpečným ID, vlastní obrazovkou a verzí z assembly.
3. Přidat referenci v Shell.csproj a explicitní instanci v Program.cs.
4. Přidat CHANGELOG a testy modulu; doplnit solution.
5. Vlastní data ukládat pouze do ModuleContext.DataDirectory.
6. Definovat vizuální profil podle [designového standardu modulů](MODULE_DESIGN_GUIDELINES.md).

Prezentační profily a vektorové kresby jsou sdílené zdrojově v
`src/Shared/VisualIdentity/` přes Compile/Link. Shell používá svůj adaptér
pro domovské karty, `RadimHub.Controls` poskytuje `ModuleSidebar`,
`ModuleBrandHeader`, `ModuleSidebarStack` a `ModuleNavigationItem`.
Modul vytváří sidebar a dodává obsah, identitu a aktuální motiv. Contracts
ani Shell nepotřebují novou službu nebo změnu modulového API.
[Rozložení F1.1](XML_FEED_EXPLORER_PHASE_F1_1.md)

Integrovaný Rozcestník 1.11.0 finalizuje tento standard beze změny modulového API
nebo schématu 4. Jeden modul má jednu společnou grafickou identitu a tři režimy:
Hero, Background a Compact; změny geometrie se provádějí na jediném místě.

Další navigační panel Shell nepřidává. Sidebar Rozcestníku je výhradně uvnitř jeho UserControl.

Etapa 1: aktivaci modulu může volitelně požadovat IModuleActivationSource.
ModuleHost ji předává Shellu. Rozcestník má vlastní UserControl a vlastní metadata
provider; cleanup na něj čeká. Podrobnosti převodu: ROZCESTNIK_INTEGRATION.md.
