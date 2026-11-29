# Evidence XML Feed Exploreru F5

Snímky jsou skutečné klientské plochy publikovaného Shellu a jeho dialogů se syntetickými XML daty při 120 DPI. Obrazový průchod používá izolovaný testovací přenos syntetické bitmapy. Síťové zásady se ověřují na produkčních pravidlech bez přístupu k dodavatelským serverům. [Zdrojový commit publikovaného sestavení](https://github.com/Boomhomer/RadimHub/commit/8270f57e3765bfa059c418df4013602c658aef2d)

| Obrazovka | Snímek |
| --- | --- |
| Globální vyhledávání, světlý motiv | [01 · Světlý motiv](screenshots/01-vyhledavani-svetle.png) |
| Globální vyhledávání, tmavý motiv | [02 · Tmavý motiv](screenshots/02-vyhledavani-tmave.png) |
| Původní a sémantické hodnoty | [03 · Hodnoty](screenshots/03-semanticke-hodnoty.png) |
| Rekonstruovaný XML výřez | [04 · XML](screenshots/04-xml-detail.png) |
| Hlavní obrázek a galerie | [05 · Obrázky](screenshots/05-obrazky.png) |
| Hromadné identifikátory a výsledek | [06 · Hromadné hledání](screenshots/06-hromadne-vyhledavani.png) |
| Detail neúplného pokrytí | [07 · Pokrytí](screenshots/07-pokryti-indexu.png) |

## Zaměření testů

Sada `f5` i všechny čtyři kombinované průchody v publikovaném Shellu prošly.

- Sada `f5` ověřuje přesnou shodu, prefix, fulltext, trigram, sémantické GUID a strukturální cesty na odlišných syntetických feedech. Ověřuje omezená pokračování, projekci, úplnost, opakované vstupy v bulk dotazu a přesné hodnoty.
- Změna aktivní generace při otevřené relaci ověřuje pokračování nad původním indexem, přesný detail staršího výsledku, obnova a uvolnění pinů a stav vypršení relace.
- Průchod publikovaným Shellem pokrývá obě témata, změnu šířky, režimy pokrytí, detail, XML, přechod do správného výskytu v Prohlížeči XML, hromadné shody a ukončení při práci.
- Obrazový průchod ověřuje načtení na vyžádání, hlavní obrázek a galerii, zrušení při změně záznamu a likvidaci zastaralé bitmapy. Limit bajtů, formát a rozměry se testují před dekódováním. Přesměrování a privátní endpointy se odmítají produkčními kontrolami používanými v transportu. TSV ověřuje počáteční nuly a ochranu před vzorcem.

### Omezené referenční ověření

Na jednom dříve kvalifikovaném lokálním UTF-16 LE feedu o velikosti 288 170 B byl v izolovaném katalogu sestaven malý selektivní index identifikátoru. Přesná shoda a návrat k identitě původního záznamu vyšly. Výstup testu obsahuje pouze stav ověření.

Převzatá kvalifikace zahrnuje síťový model [B1](../xml-feed-explorer-phase-b1/README.md), vyhledávací infrastrukturu [D1](../xml-feed-explorer-phase-d1/README.md), aktualizace [E1](../xml-feed-explorer-phase-e1/README.md), životní cyklus [F2.1](../xml-feed-explorer-phase-f2-1/README.md) a [F3.1](../xml-feed-explorer-phase-f3-1/README.md) a sémantické revize [F4.1](../xml-feed-explorer-phase-f4-1/README.md). Plošné regrese, velké benchmarky, předchozí měření F3, inventura a kvalifikace všech reálných feedů byly mimo cílený rozsah.

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f5/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-f5/tests -p:RestoreLockedMode=true
& artifacts/xml-feed-explorer-f5/tests/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe f5 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f5/hook
$env:RADIMHUB_F5_EVIDENCE = (New-Item -ItemType Directory -Path artifacts/xml-feed-explorer-f5/verified -Force).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f5/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F5_EVIDENCE
```
