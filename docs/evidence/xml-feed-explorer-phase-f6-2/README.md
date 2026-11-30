# Evidence XML Feed Exploreru F6.2

Ověření používá malé syntetické XML a izolovaný pracovní katalog. Publikovaný Windows x64 Shell a přiložený worker pocházejí ze stejného sestavení. [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/85216f07a9da907ee04c41087a304410153207db)

## Nové cílené ověření

| Scénář | Ověřený výsledek |
| --- | --- |
| Původní deklarace | `MW` zůstává megawattem při změně velikosti písmen. `mW` se nezmění na `MW`. Odstranění a změna jednotky zablokují výchozí pravidlo. Ekvivalentní alias a výslovné přepsání zachovávají původní text. Vazba bez normalizace se chová dosavadním způsobem. |
| Rozměry | Všechny tři polohy výběru hlásí stejnou chybnou osu. Pokryto chybění, neplatné číslo, nekompatibilita a konflikt, výchozí a pevná jednotka, společná deklarace XML, společná přípona a ruční přepsání. |
| Worker, index a čtení | Provenance původní a změněné přípony se shoduje v náhledu a indexu. Starý důkaz náhledu byl odmítnut. Vedle sebe byla ověřena historická hodnota bez důkazu, stav neznámý v omezené projekci a odvození jednotlivých druhů doloženého původu. Simulované tělo F6.1 zůstalo čitelné a při příštím indexování se přepsalo. Kompatibilní tělo bylo znovu použito. Neúspěšná interpretace ponechala aktivní generaci. |
| Publikovaný Shell | Při výběru výšky detail náhledu ukázal chybějící jednotku šířky i celý původní řetězec. Potvrzení bylo nedostupné. V detailu hledání byla doložená výška a vedle ní historická hmotnost s označením `Cíl pole · kg` a `Bez doložené normalizace`. |

## Screenshoty

| Snímek | Motiv | Skutečné DPI okna |
| --- | --- | ---: |
| [Chybějící jednotka konkrétní osy v náhledu](screenshots/01-diagnostika-osy.png) | Světlý | 96 |
| [Doložený převod a historická hodnota v sémantickém detailu](screenshots/02-dolozena-a-historicka-hodnota.png) | Tmavý | 96 |

## Převzatá evidence

Izolace workeru, ochrana revizí, typovaná schránka, ergonomie pracovních ploch a kvalifikace registru jednotek vycházejí z dřívějších etap. F6.2 ověřuje jen tři nové nálezy a jejich přímé dopady. Celá sada F6.1, ostatní moduly, velké benchmarky a reálné dodavatelské feedy byly mimo rozsah. Vyšší nativní DPI zůstává otevřené podle F6. [F2.1](../xml-feed-explorer-phase-f2-1/README.md) · [F4.1](../xml-feed-explorer-phase-f4-1/README.md) · [F5.1](../xml-feed-explorer-phase-f5-1/README.md) · [F6](../xml-feed-explorer-phase-f6/README.md) · [F6.1](../xml-feed-explorer-phase-f6-1/README.md)

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f6-2/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-f6-2/backend -p:RestoreLockedMode=true
& artifacts/xml-feed-explorer-f6-2/backend/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe f62 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f6-2/hook
$env:RADIMHUB_F62_EVIDENCE = (New-Item -ItemType Directory -Path ('artifacts/xml-feed-explorer-f6-2/run-' + [guid]::NewGuid().ToString('N'))).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f6-2/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F62_EVIDENCE
```
