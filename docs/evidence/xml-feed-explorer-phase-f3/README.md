# Vizuální a integrační evidence F3

Snímky jsou ze skutečného publikovaného Shellu nad syntetickým katalogem. Znázorňují běžné klientské okno 1280 × 800 px.

Pět kombinovaných syntetických scénářů a jedno měření referenčního feedu prošly v Release sestavení Windows x64 při 96 DPI. Snímky i měření odpovídají zdrojovému commitu [3278ebad](https://github.com/Boomhomer/RadimHub/commit/3278ebad3557fd21eab5965cf765815f92b7142b).

| Pohled | Evidence |
| --- | --- |
| Světlý strom a tabulka | [Snímek](screenshots/01-strom-tabulka-light.png) |
| Tmavý strom a tabulka | [Snímek](screenshots/02-strom-tabulka-dark.png) |
| Detail vnořeného záznamu | [Snímek](screenshots/03-vnoreny-detail.png) |
| Syntaxe a číslování v rekonstruovaném XML | [Snímek](screenshots/04-xml-nahled.png) |
| Statistiky profilu | [Snímek](screenshots/05-statistiky.png) |

## Cílené scénáře

| Oblast | Pokrytí |
| --- | --- |
| Samostatný dokument | Přetažení souboru, absence registrace, návrh opakované cesty, ruční změna, lazy strom a jmenné prostory |
| Tabulka a náhled | První, poslední i konkrétní řádek, atributy, opakování, nepravidelná pole, kopie hodnot, zkrácené výřezy, původní text a rekonstrukce |
| Adaptéry | ZIP, GZIP, schválené HTTP na syntetickém místním serveru, povinné schválení UNC a Windows‑1250 |
| Snapshoty | Nejnovější a historický snapshot, souběžná akvizice a retence před a po ukončení relace |
| Životnost | Chybný dokument, zrušení a rychlá náhrada, jediný element bez opakování a ukončení při probíhajícím otevření |
| Vzhled | Oba motivy, posun splitteru, skrytí a obnovení stromu a pracovní plocha při 840 × 560 px |

Kvalifikace předchozích etap zůstává v jejich vlastní evidenci. Plošné regrese a velké srovnávací benchmarky jsou mimo rozsah tohoto ověření.

## Jedno měření referenčního feedu

Průchod byl proveden v publikovaném Shellu nad místně dostupným souborem z již vybraného vzorku. Výstup obsahuje agregované metriky. Snímky vznikly v syntetické části průchodu.

| Metrika | Naměřeno |
| --- | ---: |
| Zdroj | 641 436 615 B (611,72 MiB) |
| Uzly a unikátní cesty | 10 799 507 uzlů, 75 cest |
| Záznamy na navržené cestě | 127 101 |
| Od otevření po první stránku | 57,57 s |
| Přechod na poslední záznam | 99,26 ms |
| Špičkový working set Shellu | 134,55 MiB |
| Špičkový working set workeru | 43,74 MiB |
| Dočasná navigační cache | 392,09 MiB |
| Zpracované události 100ms časovače UI | 523 |

Čas otevření zahrnuje první analýzu a vytvoření cache. Čas přechodu je naměřený z pohledu UI s kontrolou výsledku v intervalu 30 ms. Working set Shellu je maximum procesu od spuštění ověřovacího průchodu. Nové ověření UNC pokrývá schvalovací bránu. Přenos přes SMB zůstává pokrytý dřívější kvalifikací adaptéru B1.

## Opakování syntetického průchodu

Z kořene repozitáře nejprve publikujte aktuální Shell podle [postupu F2](../xml-feed-explorer-phase-f2/README.md). Následující příkazy aktivují pouze ověření F3 a vytvoří samostatný izolovaný katalog.

```powershell
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f3/hook-build
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f3/hook-build/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
$env:RADIMHUB_F3_EVIDENCE = Join-Path (Get-Location).Path ('artifacts/xml-feed-explorer-f3/review-' + [Guid]::NewGuid().ToString('N'))
$env:RADIMHUB_F3_SCREENSHOTS = '1'
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Get-Content -LiteralPath (Join-Path $env:RADIMHUB_F3_EVIDENCE 'result.json')
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F3_EVIDENCE, Env:RADIMHUB_F3_SCREENSHOTS
```
