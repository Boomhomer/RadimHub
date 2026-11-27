# Evidence B1

Nový běh ze dne 27. 11. 2026 na Windows x64, build 26200, SDK 10.0.403. Testovací aplikace i worker byly sestaveny v Release pro win-x64 pomocí locked restore a spuštěny jako self-contained apphosty. [Výstup testovacího procesu](checks.txt) · [Vypořádání nálezů](../../XML_FEED_EXPLORER_PHASE_B1.md)

## Reprodukce z kořene repozitáře

```powershell
$build = 'artifacts/xml-feeds-b1/build'
foreach ($project in 'src/RadimHub.XmlWorker','tests/RadimHub.XmlFeeds.Tests') {
    dotnet restore $project -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
    if ($LASTEXITCODE) { throw 'Restore failed' }
    $out = if ($project -like 'tests*') { 'artifacts/xml-feeds-b1/tests' } else { 'artifacts/xml-feeds-b1/worker' }
    dotnet publish $project -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o $out
    if ($LASTEXITCODE) { throw 'Publish failed' }
}
$worker = (Resolve-Path artifacts/xml-feeds-b1/worker/RadimHub.XmlWorker.exe).Path
& ./artifacts/xml-feeds-b1/tests/RadimHub.XmlFeeds.Tests.exe b1 $worker
if ($LASTEXITCODE) { throw 'B1 checks failed' }
```

Test vytváří dočasná data pod vlastním UUID v artifacts/xml-feeds/runs. TCP a TLS servery poslouchají na loopbacku. Časy workeru v protokolu zahrnují start procesu. U timeoutu je nastavený deadline 3 s. Kontrola zrušení drží otevřený handle na živý PID, požádá o zrušení během přenosu do nečtené pipe a po dokončení ověří HasExited. Nečinný callback se uvolňuje samostatnou testovací závorou. Vlastní neukončitelný Stream musí být odmítnut dříve, než se zavolá jeho ReadAsync.

Jediný velikostní vzorek pro skutečný IPC přenos má 8 395 789 bajtů, běžné XML s 1 024 opakovanými elementy. Překročí hranici 8 MiB průběžného hlášení a současně dovolí kontrolu živého kořene i finálního digestu. Čas kořene pochází přímo z přijetí rámce hostitelem. Čas dokončení zahrnuje spojení IPC úloh a exit workeru. Jedno pozorování slouží k ověření funkční cesty. Nepopisuje škálování ani změnu výkonu mezi verzemi.

Regrese HTTP měří síťové odpovědi po přejmenování a po změně skupiny, popisu, intervalu a priority. Další kontroly pokrývají přesměrování, TLS, odstraněnou cache, ztrátu spojení, změnu zdrojového oprávnění a revizi definice. Zkoušky recovery kombinují skutečný exit akvizičního procesu s deterministickými body přerušení žurnálu. Sdílený snapshot má dva katalogové odkazy.

Rozsah odpovídá změnám v hostiteli a úložišti. Matice 50/600/1 000 MB, zkoušky parseru fáze A, benchmarky SQLite fáze 0 i celá regresní sada RadimHubu zůstávají mimo tento běh. Výsledky B1 jsou nově naměřené. Samostatná zkouška vypnutí napájení, živého SMB serveru a výkonnosti při velké karanténě zůstává otevřená.
