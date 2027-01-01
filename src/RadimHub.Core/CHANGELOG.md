# RadimHub.Core

## 0.8.1 – 2027-01-01

- `ShellSettings` a `ShellSettingsStore` doplněny o volitelné klíče `restoreTabs` a `lastTabs` v rámci stávajícího schématu 1 (při výchozím vypnutí se do `settings.json` nezapisují).

## 0.8.0 – 2026-12-25

- `TaskService` doplněn o atomickou bariéru ukončování (`TryEnterShutdown`, `AbortShutdownAdmission`, `IsStopping`) zabraňující souběhu nové úlohy s nevratným shutdownem a o revizní čítač `Version` pro bezalokační aktualizaci stavové lišty a přehledu úloh (RH-010 / PLAT).

## 0.7.0 – 2026-12-20

- `TaskService` plní `ITaskService.StartTracked` a zachová stav i popis, které vrátila sama úloha. Typ `WorkResult` je nově v `RadimHub.Contracts`.

## 0.6.0 – 2026-12-14

- Nastavení Shellu ukládá tři volby chování okna. Při výchozích hodnotách se nové pole vynechá.

## 0.5.0 – 2026-12-14

- Předvolba zobrazení připnutých poznámek Memoiru na Domů (`appearance.notes`, výchozí vypnuto, výchozí hodnota se nezapisuje).

## 0.4.0 – 2026-12-13

- Přidány volitelné předvolby karet a vzhledu Domů, jejich validace a výchozí hodnoty pro starší nastavení.

## 0.3.0 – 2026-12-06

- `ModuleHost` zavírá pracovní kontext modulu ze záložky (`CloseAsync`, `ModuleCloseResult`): odmítnutí při běžící úloze nebo podle modulu, stav otevření (`IsOpen`, `IsClosing`) a modul s neúspěšným uvolněním (`IsFaulted`, `FaultedModules`), který do restartu nelze otevřít. Ukončení aplikace počká na probíhající zavírání.
- `ShellSettings.HomeLayout` a `HomeLayouts`: volitelné stabilní ID rozložení domovské obrazovky ve schématu 1. Výchozí rozložení se nezapisuje, neznámé platné ID se zachová, neplatné se odmítne jako ostatní neplatné hodnoty.
- Chybová hlášení nastavení Shellu uvádějí RadimNexus.

## 0.2.0 – 2026-12-05

- `ShellSettingsStore` ukládá nastavení Shellu přes bezpečné úložiště Storage, s kontrolou revize a volitelně přes sdílenou bránu zápisů. Přidává čtení, validaci a serializaci nastavení pro zálohu a vyřazení úložiště po obnově.
- `TaskService` přidává sledované úlohy s výsledkem a detailem, čekání na jejich dokončení a pozastavení úloh vybraných modulů před obnovou.
- Nový volitelný parametr konstruktoru `ShellSettingsStore` mění binární signaturu. Konzumenti se musí znovu přeložit.

Starší verze nemají záznam změn.
