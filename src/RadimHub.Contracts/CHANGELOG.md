# RadimHub.Contracts

## 0.3.0 – 2026-12-20

- `ITaskService.StartTracked`: modul může sám určit, jak úloha skončila (dokončena, zrušena, selhala) a čím. Výchozí implementace výsledek jen převádí, `ModuleApi.Version` zůstává.
- `WorkResult` přešel z `RadimHub.Core` do `RadimHub.Contracts`.

## 0.2.0 – 2026-12-06

- Nové volitelné rozhraní `IModuleWorkspaceClose` (RH-066 RN-02.1): modul připraví a provede zavření pracovního kontextu ze záložky Shellu. Moduly bez něj fungují beze změny; `ModuleApi.Version` zůstává.

## 0.1.0

- Výchozí kontrakty modulů (`IModule`, `ModuleInfo`, `ModuleContext`, úlohy a aktivace).
