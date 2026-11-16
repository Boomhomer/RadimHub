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

Při ukončení Shell zablokuje nové interakce, požádá úlohy o zrušení a čeká nejvýše dvě
sekundy, potom požádá moduly o ukončení s dvousekundovým limitem. Nakonec moduly uvolní.
Operace, které ignorují token, mohou fyzicky dobíhat. Limit čekání není jejich násilné
ukončení. ShutdownAsync musí být asynchronní a rychle vrátit Task; synchronně blokující
cizí implementace není tímto limitem bezpečně izolována. Budoucí moduly musí tento
kontrakt dodržet a nesmějí po Dispose používat UI. Placeholder úlohy kooperují přes Task.Delay.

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
