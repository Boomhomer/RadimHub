# Evidence E1 – cílené provozní regrese

Ve Windows x64 prošly sady `e1`, `updates`, `update-recovery`, `index-search`, `check` a `b1`. Všechny vrátily kód 0 v režimu Release self-contained s produkčním XmlWorkerem. Testovací kořeny vznikají v ignorovaném `artifacts/xml-feeds/runs` a fixture používají výhradně vlastní XML a dočasné katalogy.

| Scénář | Důkaz v testu e1 |
|---|---|
| HTTP 304 při vyčerpaném prostoru pro přenos | Po vytvoření indexu se WorkspaceBytes nastaví na 64 KiB, tedy pod skutečnou obsazenost. Check i IfChanged dojdou k podmíněné HTTP odpovědi 304, registrují novou akvizici, označí Skip, zachovají UUID generace a vynechají kroky Acquisition a Index. |
| Změněný zdroj při stejném limitu | Server vrátí 200 se změněným XML a známou délkou. TransferDiskBudget zastaví staging před tvorbou pracovního souboru. Poslední akvizice i aktivní generace zůstanou použitelné. Reindex další HTTP požadavek nevytvoří a použije svůj vlastní limit. |
| Signál po získání původního snapshotu | Test zastaví zpracování v Index. Zdroj se mezitím přepíše a přijdou opakované signály. Plánovač má možnost vyhodnotit vyzrálé signály, dokud původní pokus běží. Po uvolnění se provede ruční Check a další automatický pokus aktivuje poslední obsah bez další externí události. Deduplikace vrací stávající ticket, 257 nových čekajících položek odmítne vcelku a vypnutí politiky zneplatní starou revizi watcheru. |
| StopAsync během retence po aktivaci | Test trvale připne první generaci. Po aktivaci třetí generace odebere první dávka odstranění mezilehlé generace 256 členství. StopAsync na údržbu čeká a pak ji zruší mezi dávkami. Kandidát zůstane Current a Cleanup hlásí CanceledOrDeadline. Následující dvě RecoverIndex dokončí Deleting a ponechají sdílené hodnoty i trigram funkční v aktivní a připnuté generaci. |

Stávající přímé regrese `updates` a `update-recovery` pokrývají plánovač, retry, reverzibilitu aktivace a referenční ochranu při retenci. `index-search` kontroluje přímé mazání a piny. `check` a `b1` ověřují akviziční adaptéry včetně HTTP/TLS, validátorů, lokálních souborů, archivních limitů a recovery žurnálu. Diskový scénář omezuje konfigurační kapacitu bez zaplnění hostitelského disku. Větev AuditStorageFull pro skutečně vyčerpaný svazek se proto touto zkouškou neměří. Dřívější měření fáze E popisují nezměněnou architekturu indexu. Tato provozní oprava používá malé fixture a nevyžaduje opakování 600MB benchmarku ani rozsáhlé regrese Shellu.

## Reprodukce

```powershell
$base = 'artifacts/xml-updates-e1'
foreach ($project in 'src/RadimHub.XmlWorker','tests/RadimHub.XmlFeeds.Tests') {
    $name = Split-Path $project -Leaf
    dotnet publish $project -c Release -r win-x64 --self-contained -p:RestoreLockedMode=true --artifacts-path "$base/build" -o "$base/$name"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
foreach ($suite in 'e1','updates','update-recovery','index-search','check','b1') {
    & "$base/RadimHub.XmlFeeds.Tests/RadimHub.XmlFeeds.Tests.exe" $suite "$base/RadimHub.XmlWorker/RadimHub.XmlWorker.exe"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
```
