# Cílená evidence F3.1

Ověření běží v publikovaném Shellu pro Windows x64 s izolovaným katalogem a deterministickými syntetickými dokumenty. Pro zrušení je použit syntetický dokument s dostatkem uzlů pro spolehlivé zachycení probíhajícího parsování.

Všechny tři scénáře prošly v Release sestavení při 96 DPI. Snímek pochází ze stejného průchodu. [Zdrojový commit 53e4bee](https://github.com/Boomhomer/RadimHub/commit/53e4bee5983603fd640b0d818338f0dba71288ed)

| Scénář | Ověřované chování |
| --- | --- |
| Zavření | Uvolnění zdrojového souboru, snapshotu i cache, reset všech panelů, zavření během analýzy, žádný pozdní výsledek v UI a opětovné otevření |
| Úplnost | Vizuální i skutečné zkrácení, omezené seznamy, rozlišení prázdných, chybějících a neznámých polí, úplné i označené hodnoty ve schránce |
| Navigace | Výběr prvního i posledního řádku na načtené stránce bez dalšího čtení, dokument s jedinou stránkou i jediným záznamem, synchronizace detailu a XML |

[Zavřít dokument a označení zkrácené hodnoty](screenshots/01-zavreni-a-neuplna-hodnota.png)

Navigační strategie, limity, kvalifikace adaptérů a měření referenčního feedu pocházejí z [F3](../xml-feed-explorer-phase-f3/README.md). Plošné regrese a další měření velkých feedů byly mimo rozsah F3.1.

## Opakování

Z kořene repozitáře nejprve publikujte aktuální Shell [podle postupu F2](../xml-feed-explorer-phase-f2/README.md). Tyto příkazy aktivují pouze ověření F3.1.

```powershell
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f3-1/hook-build
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f3-1/hook-build/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
$env:RADIMHUB_F31_EVIDENCE = Join-Path (Get-Location).Path ('artifacts/xml-feed-explorer-f3-1/review-' + [Guid]::NewGuid().ToString('N'))
$env:RADIMHUB_F3_SCREENSHOTS = '1'
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Get-Content -LiteralPath (Join-Path $env:RADIMHUB_F31_EVIDENCE 'result.json')
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F31_EVIDENCE, Env:RADIMHUB_F3_SCREENSHOTS
```
