# Vizuální a integrační evidence F2

Snímky zachycují otevřená okna skutečného publikovaného RadimHubu. Vznikají při cíleném ověření F2 se samostatným katalogem, krátkými místními XML soubory a fiktivními názvy. Výsledky v tabulkách vytváří katalog, plánovač a izolovaný worker. Snímek Úloh zachycuje běžící indexaci a skutečný požadavek čekající ve frontě.

| Obrazovka | Motiv | Snímek |
| --- | --- | --- |
| Knihovna | Světlý | [Knihovna se zaregistrovanými feedy](screenshots/01-knihovna-light.png) |
| Knihovna | Tmavý | [Knihovna se stavy a skupinami](screenshots/02-knihovna-dark.png) |
| Skupiny | Světlý | [Správa skupin a počty feedů](screenshots/03-sprava-skupin-light.png) |
| Registrace | Tmavý | [Obecné údaje a členství ve skupinách](screenshots/04-registrace-dark.png) |
| Úprava politiky | Tmavý | [Spouštěče, interval, prodleva a opakování](screenshots/05-politika-aktualizaci-dark.png) |
| Detail | Tmavý | [Identita feedu a platná generace](screenshots/06-detail-dark.png) |
| Review | Světlý | [Platná a kandidátní generace](screenshots/07-review-light.png) |
| Historie | Tmavý | [Pokusy, akvizice a generace](screenshots/08-historie-dark.png) |
| Úlohy | Tmavý | [Indexace a čekající aktualizace](screenshots/09-ulohy-dark.png) |

## Opakování ověření

Použijte PowerShell z kořene repozitáře a zavřete běžící instanci RadimHubu. Samostatný ověřovací projekt se kompiluje proti publikovaným sestavením. Aktivuje se pouze při spuštění s proměnnou `RADIMHUB_F2_EVIDENCE` a pro modul používá vlastní dočasný adresář. Při průchodu obsluhuje tlačítka, dialogy a schvalovací okna.

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f2/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f2/hook-build
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f2/hook-build/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
$env:RADIMHUB_F2_EVIDENCE = Join-Path (Get-Location).Path ('artifacts/xml-feed-explorer-f2/review-' + [Guid]::NewGuid().ToString('N'))
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Get-ChildItem -LiteralPath $env:RADIMHUB_F2_EVIDENCE
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F2_EVIDENCE
```

Výsledek se zapíše do `result.json`. Případné selhání se zapíše do `failed.txt`. Použité XML, katalog a průběžné pracovní soubory vznikají pod `artifacts/`.
