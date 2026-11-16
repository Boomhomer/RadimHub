# Architektura

Shell → Core a Contracts; Shell explicitně registruje projekty modulů.
Core → Contracts. Každý modul → pouze Contracts. Moduly neznají Shell ani jiný modul.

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
1. Přidat samostatný projekt a referenci pouze na Contracts.
2. Implementovat IModule s unikátním bezpečným ID, vlastní obrazovkou a verzí z assembly.
3. Přidat referenci v Shell.csproj a explicitní instanci v Program.cs.
4. Přidat CHANGELOG a testy modulu; doplnit solution.
5. Vlastní data ukládat pouze do ModuleContext.DataDirectory.

Další navigační panel Shell nepřidává. Sidebar Rozcestníku je výhradně uvnitř jeho UserControl.
