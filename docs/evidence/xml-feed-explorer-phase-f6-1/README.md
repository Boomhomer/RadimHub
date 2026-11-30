# Evidence XML Feed Exploreru F6.1

Snímky byly pořízeny z publikovaného Windows x64 Shellu. Startup hook používá izolovaný katalog a dva malé syntetické feedy. První dodavatel zadává rozměry v `mm` a hmotnost v `g`, druhý používá `cm` a `kg`. Oba zdroje mají jednu nebo dvě syntetické položky. [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/2233cc9aab1c6af91f96e77e21e6a9af13e6136d)

## Nové cílené ověření

| Scénář | Výsledek |
| --- | --- |
| Registr a aritmetika | Prošly všechny veličiny, přesné konstanty, převody v obou směrech, shodná jednotka, aliasy, kultura, zaokrouhlení, přetečení a podtečení. |
| Určení jednotky | Prošly přípona hodnoty, atribut a párování jednotlivých výskytů, související element, předek, kořen záznamu, jmenné prostory, potvrzená přípona názvu, ruční jednotka, výchozí jednotka a přepsání. Ověřen konflikt, víceznačnost, diagnostiky neplatných hodnot a rozpočet kontextu. |
| Rozměry | Prošly oddělovače `x`, `×` a středník, změny pořadí os, případ společné jednotky i kombinace různých jednotek, česká desetinná čárka, zachování původní hodnoty a odmítnutí chybných komponent. |
| Worker, revize a generace | Prošla migrace katalogu v7, čtení staré revize a generace, shoda náhledu a indexu, zneplatnění důkazu, JSON v1/v2, změna významu pole, inkrementální shoda a rozlišení změněného kontextu, zachování aktivního a připnutého indexu při chybě a zrušení. |
| Publikovaný Shell | Prošel výběr kompatibilního cíle, konfigurace vazeb, náhled s konfliktem, zablokování potvrzení a ruční přepsání. Dvě potvrzené revize byly nastaveny pro sémantickou indexaci. Operace z Knihovny vytvořily a aktivovaly generace. Hledání našlo shodnou normalizovanou hmotnost ve dvou feedech. Detail doložil originál, zdroj a cílovou jednotku a kopie poskytla typ `Number` s hodnotou `1.5`. |

## Snímky v obou motivech

| Snímek | Motiv | Skutečné DPI okna |
| --- | --- | ---: |
| [Pevná předpokládaná jednotka](screenshots/01-pevna-predpokladana-jednotka.png) | Světlý | 96 |
| [Jednotka z atributu XML](screenshots/02-deklarace-z-atributu.png) | Světlý | 96 |
| [Oddělovač, pořadí a komponenta rozměrů](screenshots/03-kombinovane-rozmery.png) | Světlý | 96 |
| [Náhled převodu a konflikt deklarací](screenshots/04-nahled-prevodu-a-konfliktu.png) | Světlý | 96 |
| [Sémantický detail s přepsáním zdrojové jednotky](screenshots/05-normalizovany-semanticky-detail.png) | Tmavý | 96 |

## Převzatá evidence a hranice ověření

Předchozí kvalifikace pokrývají bezpečnou akvizici a izolaci workeru, úplnost zpracování XML, ochranu mapovacích revizí, bezpečnou typovanou schránku včetně vložení do Excelu a sdílené pracovní plochy. F6.1 navíc ověřuje nové spotřebitele těchto mechanismů. Celé regresní sady, všechny průchody F6, opakované testování schránky, velké benchmarky a reálné dodavatelské feedy byly mimo rozsah. Nativní vyšší DPI zůstává otevřené podle F6. [F2.1](../xml-feed-explorer-phase-f2-1/README.md) · [F3.1](../xml-feed-explorer-phase-f3-1/README.md) · [F4.1](../xml-feed-explorer-phase-f4-1/README.md) · [F5.1](../xml-feed-explorer-phase-f5-1/README.md) · [F6](../xml-feed-explorer-phase-f6/README.md)

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f6-1/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-f6-1/backend -p:RestoreLockedMode=true
& artifacts/xml-feed-explorer-f6-1/backend/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe f61 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f6-1/hook
$env:RADIMHUB_F61_EVIDENCE = (New-Item -ItemType Directory -Path ('artifacts/xml-feed-explorer-f6-1/run-' + [guid]::NewGuid().ToString('N'))).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f6-1/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F61_EVIDENCE
```
