# Vizuální a integrační evidence F3

Snímky jsou ze skutečného publikovaného Shellu nad syntetickým katalogem. Znázorňují běžné klientské okno 1280 × 800 px.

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
