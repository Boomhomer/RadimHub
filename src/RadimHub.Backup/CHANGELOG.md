# RadimHub.Backup

## 2.3.0 – 2026-12-31

- Zvýšen limit JSON payloadu jedné součásti v Backup V2 z 1 MiB na 8 MiB (zápis i čtení) kvůli tabulkám a většímu obsahu poznámek v Memoiru 0.4.0. Zálohu s payloadem nad 1 MiB starší verze nepřečte.

## 2.2.0 – 2026-12-25

- Doplněno bezpečné ruční uvolňování starších automatických záloh (`AutomaticBackups.ManualCleanup` – read-only plánování s revizní pečetí `PlanSeal` a transakční provedení pod `automatic.lock` a write-ahead protokolem `Removal` beze změny formátu Backup V2; `PLAT-F08` / `P-06` varianta B). Automatické mazání zůstává vypnuté; připnuté zálohy, Heritage R4 párované archivy a poslední ověřená záloha aktivního plánu zůstávají tvrdě chráněné.

## 2.1.0 – 2026-12-16

- Ruční záloha V2 smí mít cíl a obnova zdroj i na místním výměnném médiu (USB flash disk, paměťová karta) naformátovaném NTFS; kontroly soukromé složky, ACL, identity souborů, přesměrování a transakční publikace platí beze změny. FAT/exFAT, síťová umístění a automatické zálohy na výměnné médium se dál odmítají.
- Po ověřené a dokončené ruční publikaci se odstraní jen pracovní záznamy této operace (`ForgetCompletedManualV2`); při jakékoli pochybnosti zůstanou. Formát V2 beze změny.

## 2.0.0 – 2026-12-14

- SPB-V2-CLEANUP: globální zálohy formátu V1 již nejsou veřejnou cestou. `BackupEngine.Validate`, `ValidateFile`, `ExportManualAsync`, `PublishCopy` a `AutomaticBackups.RunIfDueAsync`, `IsDue`, `LastSuccess`, `SetPinned` jsou interní; formát V1 zůstává interně pro testy, startovní zotavení a založení evidence V2.

## 1.3.1 – 2026-12-14

- Identifikátor komponenty `Memoir` pro zálohy a obnovu.

## 1.3.0 – 2026-12-13

- Formát záloh V2 (`.rhbackup`, SPB-V2): zápis a ověření archivu, bezpečná publikace do soukromé složky na pevném místním disku NTFS, ověřené načtení existujícího archivu (síťová, výměnná a neznámá umístění, V1 a poškozený soubor se odmítnou) a oddělená evidence automatických záloh V2 s limity a ochranou místa.
- Čtení a obnova záloh V1 zůstávají beze změny.

## 1.2.0 – 2026-12-09

- Adaptéry zálohy mohou deklarovat minimální podporovanou verzi payloadu (`MinimumPayloadVersion`) a starší payload při obnově ověřit a převést; zálohy s aktuální verzí beze změny, zpětně kompatibilní (Prism IC-B).

## 1.1.0 – 2026-12-06

- `AutomaticBackups.LastSuccess()`: čas poslední ověřené automatické zálohy pro přehled domovské obrazovky. Jen čte, nebere zámek a nic nevytváří; nečitelná evidence vyvolá stejnou chybu jako `IsDue`.

## 1.0.0 – 2026-12-05

- První vydání v rámci RH-050 (Settings, Profiles & Backup). Formát globální zálohy s kontrolou integrity, ruční a automatické zálohy s retencí, ověřená kopie do externího cíle a evidence automatických záloh.
