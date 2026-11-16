# Opravy po review integrace Rozcestníku

Zdroj převzatých testů: Boomhomer/Rozcestnik, commit
d37e0130deb142c388024519d04aaf1d7cd2f774. Původní projekt se nemění.

## Opravy životního cyklu
ExitApplication pouze požádá Shell o Close. Nepřepíná trvalý stav „ukončeno“
a neskryje tray. StopMetadataAsync zastaví výpočty, ale ponechá tray dostupnou.
NotifyIcon se definitivně skryje a uvolní až při bezpečném Dispose.
Pokud Shell zavření odmítne, obnoví viditelné, neminimalizované okno a ponechá
informaci o čekající práci. Platí pro křížek, tray i zavření již skrytého okna.
Editace po zahájení shutdownu zůstává blokovaná podle původní politiky Shellu;
obnovení okna není odvolání shutdownu.

Aktivační RegisteredWaitHandle používá QueueActivation. Životnost se kontroluje
před BeginInvoke i uvnitř zařazené akce; Dispose je publikován přes volatile stav.
InvalidOperationException a ObjectDisposedException jsou ošetřeny. Unregister
nemusí zastavit již spuštěný callback, proto žádný callback nepředpokládá živé UI.

Minimum okna se počítá z aktuálního rozdílu vnější velikosti a pracovní plochy,
nikoli z pevných odhadů rámu, lišt a marginů. Vnitřní layout modulu se nemění.

## Převzaté a adaptované testy
- UpstreamStoreRegressionTests: schéma 4, BOM, unknown fields, první vytvoření,
  kolize souborů, poškození a selhání zálohy, I/O, Windows ACL a skutečný zámek,
  selhání publikace, externí změny a blokování zápisu. Historické migrace se
  netestují jako úspěch: schémata 1–3, legacy alias i unversioned formát musí
  zůstat bajtově nezměněné a odmítnuté.
- FolderMetadataRegressionTests: původních 11 deterministických scénářů cache,
  času, limitů, sdílení skenů, rušení, ukončení a férovosti síťových slotů.
  Asynchronní scénáře běží mimo WinForms synchronizační kontext.
- GroupPreferencesRegressionTests: původní 4 scénáře úklidu, přejmenování,
  zachování platných preferencí a nedestruktivního selhání zápisu.
- UpstreamUiRegressionTests: původních 6 scénářů generací, zrušení, chyb,
  režimů, skupin, hledání, řazení, scrollu a rollbacku editace. UserControl je
  vložen do izolovaného testovacího Form; není změněn na samostatné okno.
- IntegrationReviewTests: tři cesty zavření při nedokončené úloze, blokující
  metadata, obnovení tray, skutečný named event, souběžné i pozdní callbacky,
  minimum pracovní plochy a klávesová obsluha Ctrl+F / Escape.

Všechny soubory jsou v náhodných dočasných adresářích; osobní links.json se
neotevírá. Tray scénáře krátce zobrazují testovací ikonu. Clipboard a skutečné
spouštění uživatelových cest se automaticky neprovádějí. Změny DPI mezi monitory
a skutečné síťové výpadky zůstávají pro ruční ověření dle integrační dokumentace.
Běhy: dotnet run --project tests/RadimHub.Tests --configuration Release
a stejný příkaz doplněný o -- --ui. Testovací runner vrací nenulový kód při chybě.

## Výsledky ověření
Release build celé solution: úspěch, 0 chyb a 0 upozornění.
Servisní regrese: 54 úspěšných scénářů, 0 chyb.
UI regrese: 22 úspěšných scénářů, 0 chyb (včetně všech 6 scénářů review).
