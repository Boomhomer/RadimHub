# RadimHub.Integration

## 2.1.1 – 2026-12-25

- Interní read-only přístup k `Gate` a `Coordinator` v `RecoveryLifecycle` pro neinvazivní diagnostiku stavu obnovy v Nastavení Shellu (`PLAT / S-D1`).

## 2.1.0 – 2026-12-14

- Záloha a obnova skupiny Okno přenášejí minimalizaci, zavření do systémové oblasti a skrytý start. Spuštění po přihlášení zůstává místní.

## 2.0.0 – 2026-12-14

- SPB-V2-CLEANUP: obnova V1 již není veřejnou cestou (`RecoveryLifecycle.ApplyAsync` s plánem V1 je interní). Obecný průběh obnovy V2, startovní zotavení a `BackupScheduleStore` beze změny.

## 1.3.1 – 2026-12-14

- Popis vzhledu Domů v náhledu zálohy uvádí zapnutou nástěnku připnutých poznámek.

## 1.3.0 – 2026-12-13

- Přenos a obnova vzhledu Domů včetně karet, hodin a InfoCenter přes V1 a V2, včetně náhledu změn a řešení konfliktů.

## 1.2.0 – 2026-12-13

- Životní cyklus obnovy provádí obnovu V1 i V2 jedním průběhem: zmrazení editorů, pozastavení úloh, drain, sdílený zápisový zámek, blokace po potvrzení a řízený restart.

## 1.1.0 – 2026-12-06

- Payload zálohy Shellu (verze 1) přenáší volitelné rozložení domovské obrazovky ve skupině Vzhled. Výchozí rozložení se nezapisuje, takže zálohy uživatelů s Classic Grid přečte i starší verze; dosavadní zálohy zůstávají obnovitelné.

## 1.0.0 – 2026-12-05

- První vydání v rámci RH-050 (Settings, Profiles & Backup). Životní cyklus obnovy pro Shell: registrace komponent, zmrazení editorů, plán automatických záloh a místní schválení obsahu XML.
