# Evidence XML Feed Exploreru F5.1

Cílený scénář `RADIMHUB_F51_EVIDENCE` v existujícím startup hooku používá izolovaný katalog a malé syntetické XML. Spouští se v publikovaném `artifacts/current/RadimHub.Shell.exe`. Interval obnovy se v testu zkracuje, pořadí zrušení a uvolnění určuje synchronizační bod s následným ověřením řádků `GenerationPins`.

Všechny čtyři scénáře prošly v kombinovaném průchodu. Excel 16.0 při běžném vložení do nového prázdného sešitu zachoval `000042` jako text, záporné a desetinné číslo jako čísla, tabulátor, nový řádek, české znaky i prázdnou buňku. Hodnoty začínající ASCII nebo Unicode variantou znaku vzorce zůstaly textem. Sešit se zavřel bez uložení. Formát `UnicodeText` ověřují aserce geometrie a bezpečného zápisu. Přesné chování jiných verzí Excelu a dalších editorů se zde neměřilo.

| Scénář | Ověření |
| --- | --- |
| A · Úplnost | Úplný a omezený strom, skutečný ořez, hranice ve staré generaci, prázdný atribut a element, vizuální výpustka, kopie s označením |
| B · Piny | Současná práce s dotazem a modálním detailem, historická generace při navigaci do prohlížeče, zámek SQLite, expirace, změna vstupu, odchod a ukončení |
| C · Schránka | Typované XML a textová záloha, prázdné a rizikové hodnoty, data s více řádky, kontroly rozpočtu a simulovaná chyba zápisu |
| D · Geometrie | Výběr v seřazené tabulce, přesunutý a skrytý sloupec, mezery včetně celého řádku, kopie buňky a celého řádku, shoda klávesy a nabídky |

## Snímky

Snímky zachycují skutečná okna publikovaného sestavení v rozlišení 96 DPI. Zachycená data jsou syntetická. [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/1d2decd0e825db530f8f95e41beed2894afab4c3)

- Tmavý rozšířený detail se zkrácenou hodnotou, nejistými uzly a prázdným atributem. [Omezený výřez indexu](screenshots/01-omezeny-indexovy-vyrez.png)
- Světlá seřazená tabulka s nesouvislým výběrem a hlášením schránky. [Výběr a kopírování](screenshots/02-vyber-a-kopirovani.png)

## Převzatá evidence

Zůstává platná [evidence F5](../xml-feed-explorer-phase-f5/README.md) včetně předchozího ověření vyhledávání a reálných referenčních feedů. Rozsah F5.1 je omezen na uvedené čtyři nálezy a jejich integrační body. Kompletní regresní sady, ostatní moduly, opakovaná kvalifikace reálných feedů a nové výkonnostní benchmarky nejsou součástí průchodu.

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f5-1/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f5-1/hook
$env:RADIMHUB_F51_EVIDENCE = (New-Item -ItemType Directory -Path artifacts/xml-feed-explorer-f5-1/verified -Force).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f5-1/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F51_EVIDENCE
```
