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
