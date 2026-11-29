# Cílená integrační evidence F2.1

Ověření běží v publikovaném Release sestavení Windows x64 se syntetickým XML a samostatným katalogem. Testy pozastaví skutečnou aktualizaci na začátku kontroly zdroje a odblokují ji až po ověření požadovaného chování.

Všech šest kombinovaných scénářů prošlo.

| Scénář | Ověřené chování |
| --- | --- |
| Překryv požadavků | Hromadná operace a samostatná operace sdílejí ticket. Zrušení hromadné operace zruší výhradní čekající ticket a sdílená operace doběhne pro samostatný požadavek. |
| Poslední vlastník a souběh | Po zrušení posledního vlastníka zůstává položka Shellu rozpracovaná do konce skutečné práce. Nový požadavek nepřebere rušený ticket. Souběh ukončení a zrušení zachová jeden koncový výsledek. |
| Automatická práce | Po zrušení posledního sledovatele pokračuje skutečná intervalová aktualizace, kterou vlastní plánovač. |
| Zrušení v Úlohách | Tlačítko zruší skutečný ticket i při dvou aktivních sledovatelích. Obě položky Shellu skončí jako zrušené. |
| Čtení detailu | Opakované otevření nevytváří globální položky. Rychlé přepnutí zobrazuje detail naposledy vybraného feedu. |
| Ukončení modulu | Probíhající aktualizace a čtení dojdou do skutečného konce. Modul čeká i na čtení, které zůstalo rozpracované po skončení aktualizace. |

Pro vzhled se přebírají [snímky F2](../xml-feed-explorer-phase-f2/README.md). Plné regrese F1, F2, backendu a ostatních modulů, vizuální regrese a velké benchmarky jsou mimo rozsah F2.1.

## Opakování

Z kořene repozitáře nejprve publikujte aktuální Shell podle [postupu F2](../xml-feed-explorer-phase-f2/README.md). Následující příkazy spouští jen cílené ověření F2.1. Výsledky jsou v `result.json` a případné selhání v `failed.txt`.

```powershell
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f2-1/hook-build
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f2-1/hook-build/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
$env:RADIMHUB_F21_EVIDENCE = Join-Path (Get-Location).Path ('artifacts/xml-feed-explorer-f2-1/review-' + [Guid]::NewGuid().ToString('N'))
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Get-Content -LiteralPath (Join-Path $env:RADIMHUB_F21_EVIDENCE 'result.json')
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F21_EVIDENCE
```
