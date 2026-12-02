# Architektura

Shell registruje Rozcestník, Image Converter, XML Feed Explorer a Kalendář explicitně. Image Converter D3b
vlastní pracovní seznam a nastavení, spouští dávky v RadimHub.ImageProcessing
a přes TaskService sleduje průběh, zrušení a dokončení. ImageProcessing volá
Magick.NET-Q8-x64 15.1.0 a načítá samostatnou nativní DLL. Konkrétní win-x64
balení popisuje [E2](IMAGE_CONVERTER_PHASE_E2.md).

Shell → Core a Contracts; Shell explicitně registruje projekty modulů.
Core → Contracts. Moduly → Contracts; schválená úzká výjimka ve fázi B:
Image Converter → také RadimHub.ImageProcessing. Moduly s adaptéry RH-050 (Kalendář, Rozcestník) smějí odkazovat
na Storage, Backup a Restore, nikoli na Core či Integration. Moduly neznají Shell ani jiný modul.
ImageProcessing je samostatná net10.0 knihovna bez WinForms a bez závislosti
na Contracts/Core/Shellu/modulech. Podrobnosti: [obrazový engine](IMAGE_PROCESSING_ARCHITECTURE.md).

XML Feed Explorer používá Contracts, Controls a XmlFeeds. XmlFeeds používá
XmlProcessing a spouští izolovaný XmlWorker přes schválený WorkerClient.
Shell zahrne do výstupu worker s vlastním běhovým prostředím win-x64 přes
sestavovací referenci. Pro host i worker se použije tentýž projekt XmlProcessing.
Modul inicializuje katalog a plánovač při prvním zobrazení přes TaskService a
čeká na StopAsync ve svém ShutdownAsync.

Kalendář používá Contracts, Controls, zdrojově sdílené VisualIdentity a úzké knihovny
bez WinForms Storage, Backup a Restore (bezpečné úložiště, záloha a obnova RH-050).
Nespouští úlohy ani další procesy. Data (`Data/`) jsou neměnný dokument
s bezpečným úložištěm a nezávisí na WinForms. UI (`UI/`) nad nimi drží jediný
editor zápisu. `ShutdownAsync` uloží rozepsaný text, nebo nabídne jeho kopii
a skončí bez výjimky až po odpovědi uživatele. Podrobnosti: [Kalendář](KALENDAR.md).
[Integrace F1](XML_FEED_EXPLORER_PHASE_F1.md)

IModule poskytuje ModuleInfo (ID, název, popis, textová ikona, verze a API),
UserControl Screen, Initialize(ModuleContext), ApplyTheme, ShutdownAsync a Dispose.
ModuleContext nabízí oddělenou datovou cestu, ITaskService a token životnosti.
API je nyní 1; nekompatibilní registraci host odmítá. Nejde o dynamické pluginy.

ModuleHost inicializuje modul při prvním otevření a uchovává stejnou instanci i UserControl.
Domů pouze skryje modul; přepínání neruší úlohy. Téma dostanou i později otevřené moduly.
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
