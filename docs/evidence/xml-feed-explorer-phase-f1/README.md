# XML Feed Explorer F1 – ověření

## Spuštění a reprodukce

Projekt se sestavuje z kořene RadimHubu s .NET SDK 10. Příkaz pro čistý lokální
publikační výstup na Windows x64:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false `
  --artifacts-path artifacts/xml-feed-explorer-f1/build -p:RestoreLockedMode=true `
  -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false `
  -o artifacts/current
```

Používaný EXE je `artifacts/current/RadimHub.Shell.exe`. Shell očekává .NET
Desktop Runtime 10 x64. Worker běží z `artifacts/current/XmlWorker/`
s vlastním runtime. Závislosti SQLite a XmlFeeds patří do kořene sestavení.

Cílený UI runner je `tests/RadimHub.Tests` s přepínači
`--xml-feed-explorer-f1`, `--shell-ui`, `--module-design` a
`--converter-workspace-release <adresář snímků>`. Backendový runner
`tests/RadimHub.XmlFeeds.Tests` přijímá `updates`, `e1` nebo
`update-recovery` a cestu k publikovanému workeru.

## Snímky publikované aplikace

Lokálně pod `artifacts/xml-feed-explorer-f1/screenshots/`. Záznamy
`capture.json` a `capture-states.json` uvádějí cestu ke skutečně běžícímu EXE,
cestu workeru, registraci, rozměry klienta a DeviceDpi. Snímky vznikly přes
Win32 PrintWindow z publikované aplikace s izolovaným katalogem. Řádek
„Ověřovací feed (test)“ pochází z proběhlé aktualizace malého testovacího XML.

| Obrazovka | Snímky |
|---|---|
| Domovská se všemi moduly | `01-shell-dark.png`, `02-shell-light.png` |
| Přehled prázdného katalogu | `03-overview-empty-light.png`, `04-overview-empty-dark.png` |
| Navigace, focus a připravované sekce | `05-viewer-placeholder-light.png`, `06-mapping-placeholder-dark.png` |
| Chyba při obsazeném katalogu a opakování | `07-catalog-error-dark.png`, `08-catalog-error-light.png` |
| Načítání při čekání na SQLite | `09-catalog-loading-light.png`, `10-catalog-loading-dark.png` |
| Přehled s provedenou aktualizací | `11-overview-result-dark.png`, `12-overview-result-light.png` |

## Nová ověření

| Kontrola | Výsledek | Lokální záznam v `artifacts/xml-feed-explorer-f1/` |
|---|---|---|
| `--xml-feed-explorer-f1` | 5/5. Registrace, přechody mezi moduly a sekcemi, živý motiv, prázdný i existující katalog, blokovaný zápis SQLite, dvě selhání a opakování otevření, uložení a obnova sekce, zachování novějšího schématu. Automatická aktualizace doběhla v pozadí. Při retenčním úklidu Shell odložil zavření, zrušil čekající pokus a následně uvolnil zámek. | `ui-f1.log` |
| `--shell-ui` | 10/11. Stejný neúspěch na F1 a schváleném E1 při kontrole kontrastu akce Rozcestníku ve světlém motivu při hoveru. | `ui-shell.log`, `baseline-shell.log` |
| `--module-design` | 8/9. Značka XML Feed Exploreru prošla sdíleným vykreslením a kontrastem. Referenční porovnání pixelů artworku Image Converteru selhalo také na E1. | `ui-artwork.log`, `baseline-artwork.log` |
| `--converter-workspace-release` | 1/1. Rozložení a ovládání pracovního seznamu, motivy, verze v dialogu O aplikaci. | `ui-converter.log` |
| `updates`, `e1`, `update-recovery` | Všechny tři běhy prošly s přiloženým workerem. Pokryly aktivaci, rušení, retenci, obnovu po přerušení a migraci katalogu 5 → 6. | `backend-updates.log`, `backend-e1.log`, `backend-recovery.log` |
| Windows x64 | Release publish s uzamčenými závislostmi. Manifest ověřuje 221 souborů, binární shodu XmlProcessing u hostitele a workeru, přítomnost nativní SQLite a původní hash nativní knihovny Image Converteru. Skutečný publikovaný Shell spustil worker a získal výsledek Current. | `publish.log`, `current-manifest.json`, `capture.json` |

Cílený rozsah pokrývá nový WinForms modul, změněné mapování sdílené identity,
čtecí projekci katalogu a balení workeru. Základní rozložení a kompaktní značka
prošly automatizovanou kontrolou měřítek 100 %, 125 %, 150 % a 200 % v obou
motivech. Vizuální kontrola publikovaného Shellu proběhla na jediném monitoru
při 96 DPI, všechny snímky mají 1220 × 720 px. Ruční přesun mezi monitory
s odlišným DPI zůstává k ověření. Kompletní regresní sada backendu, 600MB
benchmark, velké kvalifikační indexy a zkouška čisté instalace Windows jsou
mimo rozsah F1.
