# Evidence XML Feed Exploreru F4.1

## Cílené scénáře

| Oblast | Ověření |
| --- | --- |
| Limit a kompatibilita | 32, 39 a 128 polí v náhledu skutečného izolovaného workeru a při JSON round-trip. Odmítnuto 129 polí a 33 jmenných prostorů. Malý sémantický index se 128 vybranými poli, inkrementální opětovné použití a kontrola selektivního indexu. |
| IPC a zdrojové rozpočty | Odpověď s mapovaným záznamem překračujícím jeden IPC úsek. Odmítnutí příliš velkého požadavku, jednotlivé hodnoty a souhrnu mapovaných hodnot. Přenos 256 strukturovaných diagnostik indexačního workeru. |
| Archivované pole | Ochrana významu archivovaného předchůdce bez přímých mapovacích závislostí, ochrana řetězce při odstranění a pokusech o změnu importem, zachování prezentačních úprav. Editor umožňuje změnu názvu a zobrazuje zamčené významové položky. |
| Potvrzení s důkazem | Úspěch s platným důkazem a odmítnutí bez důkazu, s neúplným nebo neúspěšným náhledem, chybným klíčem nebo při zrušení. Kontrola rozdílného feedu, akvizice včetně akvizice se stejným hashem, strukturálního profilu, selektoru, transformace, jmenného prostoru, pořadí klíče a významu sémantického pole. |
| Souběh a UI | Závod uložení konceptu a potvrzení zachovává konzistenci a neměnnost revizí. Publikovaný editor zobrazuje 39/128 vazeb, změnou výběru ruší důkaz, odmítá zastaralý důkaz po externí změně konceptu a po novém náhledu potvrzuje aktuální konfiguraci. Existující aktivní generace a historická revize prošly kontrolou. |

Sada `f41` i oba cílené průchody v publikovaném Shellu prošly. Používají malé syntetické XML dokumenty v izolovaném katalogu. Snímek z publikovaného sestavení je pořízen při 120 DPI. [Náhled 39 vazeb](screenshots/01-nahled-39-vazeb.png) · [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/3e64ff0a16828ae3a2ed39b4dad4ebe6d0633d03)

Předchozí kvalifikace akvizice, workeru, indexace a životního cyklu zůstává doložena v [evidenci F4](../xml-feed-explorer-phase-f4/README.md). Plošná regrese F4 a ostatních etap, velké benchmarky, inventura a opakování kvalifikace dodavatelských dat byly mimo cílený rozsah F4.1.

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f4-1/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-f4-1/tests -p:RestoreLockedMode=true
& artifacts/xml-feed-explorer-f4-1/tests/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe f41 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f4-1/hook
$env:RADIMHUB_F41_EVIDENCE = (New-Item -ItemType Directory -Path artifacts/xml-feed-explorer-f4-1/verified -Force).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f4-1/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F41_EVIDENCE
```
