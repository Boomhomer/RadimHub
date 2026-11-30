# Evidence XML Feed Exploreru G1

Ověření používá syntetické XML a izolované katalogy. Průchod Shellu pořizuje skutečné snímky Windows x64 sestavení a kontroluje identitu procesu i zdrojovou revizi. [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/2ff83399eb35447a46515163e2cacb11f480b9f6)

## Cílené ověření

| Část | Ověření |
| --- | --- |
| Identita a pokrytí | Shodný GTIN i identifikátor s počátečními nulami, hranice složeného klíče, výslovný ořez a velikost písmen, chybějící složka, opakovaná a rozdílná hodnota, duplicity a stránkování členů. Feed bez indexu, strukturální a selektivní index, částečná sémantická projekce a rozlišení jistoty nepřítomnosti. |
| Hodnoty | Textová shoda a rozdíl, prázdná a chybějící hodnota, pořadí čísel `2` a `10`, minimum a maximum, nulový základ, obě tolerance, shodná a rozdílná měna, chybějící daňový základ, posloupnost i množina a omezená galerie. |
| Historické definice a jednotky | `850 mm` a `85 cm`, různé délky, jednotka z verze F6.2, simulovaná provenance F6.1, historická hodnota bez důkazu, ruční předpoklad, podmíněná srovnatelnost, nesrovnatelný neznámý fyzikální cíl a nový GUID po změně významu. |
| Relace | Aktivace novější generace při běžící relaci, detail původního záznamu, průběžná obnova krátkého pinu během dlouhé operace, zrušení, částečný výsledek při limitu a uvolnění pinů i dočasného úložiště. |
| Publikované UI | Rozsah kombinující skupinu a jednotlivé feedy. EAN a poté značka s PN, ceny včetně podmíněného základu, dostupnost, normalizovaná a historická délka, duplicita, neúplné pokrytí, filtr, původní detail po aktivaci nové generace, bezpečná kopie textového klíče i číselné ceny, zrušení nové operace a uvolnění pinů při ukončení modulu během další operace. |

## Měření

Jeden dataset má tři feedy po 12 000 záznamech. Identifikátory se zčásti překrývají a některé se opakují ve stejném zdroji. Porovnávají se čtyři pole včetně ceny a výšky. Čas přípravy indexů a akvizice je mimo analytická měření. Pracovní sada je vzorkovaná v procesu testovacího běhu v 30ms intervalu.

Vstupní XML zabralo 2 987 951 bajtů. Z 36 000 záznamů vzniklo 23 979 identit, z toho 23 s více záznamy v některém feedu. Porovnání skončilo bez dosažení rozpočtu.

| Operace nebo prostředek | Naměřeno |
| --- | ---: |
| Vytvoření analytického přehledu | 7,261 s |
| První stránka se 40 identitami | 16,2 ms |
| Následující stránka | 6,0 ms |
| Otevření detailu identity | 7,1 ms |
| Vzorkovaná pracovní sada před během a maximum během analýzy | 80,1 → 94,7 MiB |
| Velikost dočasné databáze | 49,4 MiB |
| Od požadavku na zrušení po ukončení | 116,0 ms |

## Screenshoty publikovaného Shellu

| Snímek | Motiv | Skutečné DPI |
| --- | --- | ---: |
| [Nastavení rozsahu a identity](screenshots/01-nastaveni-porovnani.png) | Světlý | 96 |
| [Souhrn, výsledky a přítomnost](screenshots/02-souhrn-a-vysledky.png) | Světlý | 96 |
| [Filtr nejednoznačných identit a konkrétní záznamy](screenshots/03-nejednoznacna-identita.png) | Světlý | 96 |
| [Porovnání hodnot, základ, původ a rozpětí](screenshots/04-porovnani-hodnot.png) | Světlý | 96 |
| [Pokrytí a feed bez indexu](screenshots/05-pokryti-tmavy-motiv.png) | Tmavý | 96 |
| [Složená identita](screenshots/06-slozena-identita.png) | Tmavý | 96 |

## Převzatá evidence a hranice ověření

Izolace workeru, aktivace generací, ochrana revizí, bezpečnost typované schránky, ergonomie pracovní plochy a pravidla normalizace vycházejí z dokončených etap. G1 znovu ověřuje jejich přímou integraci v Analýze. Plošné regrese, velké benchmarky XML, opakovaná kvalifikace schránky a reálné dodavatelské feedy byly mimo rozsah. Vyšší nativní DPI patří do kvalifikace etapy H. [F2.1](../xml-feed-explorer-phase-f2-1/README.md) · [F4.1](../xml-feed-explorer-phase-f4-1/README.md) · [F5.1](../xml-feed-explorer-phase-f5-1/README.md) · [F6](../xml-feed-explorer-phase-f6/README.md) · [F6.2](../xml-feed-explorer-phase-f6-2/README.md)

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-g1/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-g1/backend -p:RestoreLockedMode=true
$test = 'artifacts/xml-feed-explorer-g1/backend/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe'
& $test g1 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
& $test g1-perf artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-g1/hook
$env:RADIMHUB_G1_EVIDENCE = (New-Item -ItemType Directory -Path ('artifacts/xml-feed-explorer-g1/run-' + [guid]::NewGuid().ToString('N'))).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-g1/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_G1_EVIDENCE
```
