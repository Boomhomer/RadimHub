# RadimHub.Restore

## 1.1.1 – 2026-12-25

- Oprava `RestoreCoordinator.ExportDiagnostic` při kontrole překryvu registrovaných cílů v produkční kompozici: bezpečně kontroluje pouze cíle se skutečnou cestou na disku a nevyvolává falešnou výjimku u nelokálních legacy cílů (`PLAT / S-D1`).

## 1.1.0 – 2026-12-13

- Transakční obnova záloh V2: náhled ze stagingu, vazba plánu na ověřený archiv, kontrola místa, souborové a kolekční cíle (sada Prism), rollback a startovní zotavení sdílené s V1.

## 1.0.1 – 2026-12-06

- Hlášení o zápisu, který brání zahájení obnovy, uvádí RadimNexus.

## 1.0.0 – 2026-12-05

- První vydání v rámci RH-050 (Settings, Profiles & Backup). Transakční obnova přes více úložišť: žurnál, bod návratu, rollback, startovní zotavení a ochrana soukromé složky Recovery.
