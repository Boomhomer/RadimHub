# Sladění vzhledu Rozcestníku se Shellem

Pracovní větev: `feature/rozcestnik-ui-alignment`, základ `3d17c16`.

## Rozsah

Rozcestník přebírá tmavý nebo světlý motiv z RadimHubu. Zachovává vlastní sidebar,
rozměry a hustotu dlaždic, seznamu i Condensed, hledání, skupiny, řazení, metadata
a všechny dosavadní akce. Tmavá paleta používá #101D2B / #172A3B / #203549,
tyrkysový akcent #21B7AA a světlý akcent #70DDD0. Světlá paleta používá #F4F7FA,
bílé povrchy a akcent #087F77. Sidebar zůstává tmavý i ve světlém motivu.
Původní významové barvy ikon, skupinových teček a proužků položek zůstávají.
Texty na zvýrazněných kartách se zesvětlují, aby zůstaly čitelné.

Duplicitní číslo verze v patičce nahrazuje odkaz „Přehled změn“. Původní akce
otevření changelogu zůstává. Verze je dostupná v headeru a v O aplikaci Shellu.

## Palety a jejich životnost

- `ModulePalette` je neměnná paleta modulu, nezávislá na projektu Shell.
- `RozcestnikModule.ApplyTheme` si pamatuje motiv před inicializací a aplikuje jej
  na novou obrazovku před jejím zobrazením. Za běhu přebarvuje tutéž instanci.
  Po zahájení shutdownu nepředává další změny motivu do obrazovky.
- `UiTheme.Bind` registruje konkrétní významové barevné vlastnosti při sestavování
  UI. Registry používají ConditionalWeakTable a slabé reference; neudržují
  odstraněné karty nebo dialogy v paměti. Změna palety iteruje tyto registrace,
  nikoli všechny Controls s odhadováním barev. Nevytváří znovu pracovní plochu.
- Vlastní komponenty a renderery čtou aktuální paletu svého vlastníka při kreslení.
  Výchozí světlé tokeny `UiTheme` nejsou globálním přepínačem motivu. Dvě instance
  modulu mohou mít nezávislé palety. Pojmenované role zachovávají hover, selected,
  focus a dočasnou zpětnou vazbu kopírování.
- Dialogy sledují paletu modulu včetně vnořeného přesunu položek. Při Dispose
  ruší odběr změn palety. RichEdit při změně motivu odemkne programově chráněné
  formátování, aktualizuje barvy a obnoví výběr a zobrazenou část dokumentu.
- Změna motivu nevolá DisplayItems, nenačítá data, neukládá preferences,
  nemění generační tokeny ani nerestartuje skenování metadat.

LinkStore, LinkData, schéma 4, migrační politika, souběhový mutex, aktivační callback,
tray, globální zkratka a bezpečné ukončování zůstávají beze změn. Jádro, Contracts,
Shell ani Image Converter se neupravují. Původní repozitář Rozcestníku se nemění.

## Ověření

```text
dotnet build RadimHub.slnx --configuration Release --no-restore
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
```

`RozcestnikThemeTests` přidává šest scénářů: první otevření a izolace instancí,
zachování hledání/skupiny/scrollu/výběru/řazení a instancí ovládacích prvků ve všech
režimech, aktuální barvy a kontrast, dialogy a menu, pokračování sdíleného skenu,
zápis schématu 4 a řízené ukončení po opakovaných změnách motivu. Testy mají vlastní
náhodné dočasné soubory a soukromé mutexy. Kontrolují i bajtově shodný JSON před
a po změnách motivu. Dosavadní regresní testy zůstávají; pouze očekávání motivu
Rozcestníku v testu Shellu nyní odpovídá skutečné implementaci ApplyTheme.
Ověření dialogů běží v samostatném testovacím procesu, aby předchozí scénáře
ukončování neovlivnily pomocné nativní okno WinForms při vytváření ComboBoxů.
Produkční inicializace těchto vstupů zůstává zachovaná.

Výsledky na Windows / .NET 10: Release build bez chyb a upozornění, servisní
regrese 54/54 a celý UI běh 39/39 (33 dosavadních + 6 nových scénářů).

Snímky jsou skutečným vykreslením otevřeného modulu s ukázkovými daty z dočasného
JSON, získaným přes PrintWindow. Osobní soubor se nepoužívá.
Zachycují schválený vzhled před finalizací verze; header na nich ještě uvádí 1.9.0.

```text
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --rozcestnik-theme --screenshots docs/screenshots
```

![Rozcestník – tmavý motiv](screenshots/rozcestnik-dark.png)
![Rozcestník – světlý motiv](screenshots/rozcestnik-light.png)

## Omezení a verze

Standardní MessageBox a systémové dialogy pro výběr souboru nebo složky zachovávají
vzhled Windows. Nativní části vstupů, scrollbary a rám oken se nadále vykreslují
systémově; nejsou nahrazované vlastními implementacemi. Totéž platí pro výběr
textu, nativní výběr řádku ListBoxu a standardní tooltipy. Barvy obsahu vstupů,
owner-drawn seznamy ComboBox a kontextové nabídky motiv respektují. Přesuny mezi
monitory s různým DPI a skutečná čtečka obrazovky nadále vyžadují ruční ověření.

Synchronizace motivů byla schválena a finalizována ve verzi Rozcestníku **1.10.0**.
Následná vizuální identita je finalizována v modulu 1.11.0.
Aktuální verze: Shell 0.2.0, Rozcestník 1.11.0, Image Converter 0.1.0,
Core a Contracts 0.1.0. Datové schéma zůstává 4; žádná migrace se nepřidává.
