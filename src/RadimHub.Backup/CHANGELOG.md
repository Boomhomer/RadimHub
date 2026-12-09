# RadimHub.Backup

## 1.2.0 – 2026-12-09

- Adaptéry zálohy mohou deklarovat minimální podporovanou verzi payloadu (`MinimumPayloadVersion`) a starší payload při obnově ověřit a převést; zálohy s aktuální verzí beze změny, zpětně kompatibilní (Prism IC-B).

## 1.1.0 – 2026-12-06

- `AutomaticBackups.LastSuccess()`: čas poslední ověřené automatické zálohy pro přehled domovské obrazovky. Jen čte, nebere zámek a nic nevytváří; nečitelná evidence vyvolá stejnou chybu jako `IsDue`.

## 1.0.0 – 2026-12-05

- První vydání v rámci RH-050 (Settings, Profiles & Backup). Formát globální zálohy s kontrolou integrity, ruční a automatické zálohy s retencí, ověřená kopie do externího cíle a evidence automatických záloh.
