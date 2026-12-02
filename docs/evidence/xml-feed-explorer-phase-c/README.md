# Evidence fáze C

Nové měření 27. 11. 2026 na Windows x64 build 26200, Intel Core i7-10510U, 16 942 501 888 B RAM, .NET SDK 10.0.403, Release, self-contained win-x64. Binárky vznikly pomocí locked restore. Test pracuje pod vlastním UUID v ignorovaném artifacts/xml-feeds/runs. Syntetická XML po uzavření vlastních souborů uklidí. [Výstup funkčních testů](checks.txt) · [Čtyři měřené průchody](results.jsonl)

## Měření

| Vstup | Vyhodnocení | Záznamy / hodnoty | Přímý průchod (s) | Celá IPC cesta (s) | MB/s | Zápis výsledků workerem (s) | XElement a XPath (s) | Peak host / worker (MiB) |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 50 MB | stream | 3 023 / 16 627 | 1,62 | 2,79 | 17,9 | 0,243 | 0 | 56,6 / 46,0 |
| 50 MB | XPath | 3 023 / 16 627 | 1,18 | 4,50 | 11,1 | 0,406 | 0,234 | 57,8 / 47,3 |
| 600 MB | stream | 36 283 / 199 557 | 6,11 | 14,48 | 41,4 | 1,220 | 0 | 55,7 / 46,9 |
| 600 MB | XPath | 36 283 / 199 557 | 8,70 | 13,91 | 43,1 | 1,066 | 0,416 | 55,7 / 46,0 |

Vstup má přesně 50 000 000 nebo 600 000 000 bajtů. Čtyři opakující se varianty mají textový identifikátor s nulami, název, opakované obrázky, volitelný stav zásoby, vnořený parametr a popis o 16 KiB. Mapuje se pět polí. Obě varianty vracejí shodný počet hodnot. Ve druhé variantě se ekvivalentní výběr `field/v` mění na `field[key='color']/v`. Kontroluje se také identita snapshotu a počet záznamů.

Přímý průchod používá v testovacím procesu výhradně důvěryhodný generovaný vstup. Zahrnuje čtení, SHA, strukturální analýzu, vyhodnocení a spotřebu řádku bez serializace. Produkční cesta zahrnuje start jobu, obě pipe, hash na obou stranách, extrakci, čtení všech výsledků u hostitele i ověření exitu. Z příjmu workeru při 600 MB odešlo přes stdout přibližně 20,42 MB rámcovaných výsledků. WritingMs měří čas serializace a zápisu odpovědí workeru včetně čekání na pipe před závěrečným rámcem. SubtreeEvaluationMs měří vytvoření stromu z přijatých událostí a výběr přes XPath. Příprava událostí se započítává do celkového času.

Časy jsou jednotlivá pozorování bez řízené OS cache či ustálení JIT. Přímý průchod běžel vždy před izolovaným průchodem a stream před fallbackem. Rozdíl celkových časů zahrnuje také plánování procesů a I/O. Menší čas druhé IPC varianty při 600 MB proto nedokládá rychlejší XPath. Peak je pracovní množina procesu, hostitelská zahrnuje generátor i přímý průchod. Dvanáctinásobná velikost vstupu přinesla přibližně dvanáctinásobek výsledků při podobných maximech paměti. To spolu s pevnými kvótami doložilo škálování pro tuto strukturu bez samostatného běhu 1 GB.

## Cílené testy

- Ověření životnosti B1 včetně zániku PID, watchdogu, zablokovaného callbacku, odmítnutého vstupního streamu a původní protokolové odpovědi.
- Skutečný RHM2 worker, vícefragmentová hodnota, zahlcená fronta, zrušení, porušení rozpočtu, nedokončené rámce, chybná výzva, nesprávný hash na straně workeru i nezávislá kontrola v hostiteli, data po závěru.
- Různé záznamové struktury, jediný kořen, konkrétní pořadí náhledu, namespace, atributy, predikáty, smíšený obsah, opakované a prázdné hodnoty, whitespace, úvodní nuly, transformace i chybné interpretace.
- Migrace nad existujícími zdroji, snapshotem a validátorem, vynucený konflikt DDL a rollback, revize, duplikace mezi feedy, ochrana potvrzeného významu, bezpečný import zdrojů a redakce vzorků.
- Pozorované změny namespace, druhu, kardinality, četnosti a typu. Kořen bez opakování, absence volitelné cesty s nízkou jistotou, přesun a přejmenování pouze jako návrhy. Samostatné reporty kompatibility včetně kvót, chybějících povinných polí, záznamů a namespace.
- Opakovaný obsah bez duplikace historie, čtení po odstranění XML a odmítnutí srovnání různých algoritmů.

Změny zasahují hostitelskou knihovnu, nový eventový sink a worker. Pokryty jsou jejich produkční rozhraní a sdílený životní cyklus. Testy UI, stávajících modulů, úplná matice XML fáze A, SQLite FTS a benchmarky předchozích etap nebyly součástí tohoto běhu. Měřená cesta nepoužívá import záloh ani sémantické návrhy v katalogu. Jejich následné dokončení pokrývá finální funkční běh.

## Reprodukce z kořene repozitáře

```powershell
$build = 'artifacts/xml-feeds-c/build'
foreach ($item in @(@('src/RadimHub.XmlWorker','worker'), @('tests/RadimHub.XmlFeeds.Tests','tests'))) {
    dotnet restore $item[0] -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
    if ($LASTEXITCODE) { throw 'Restore failed' }
    dotnet publish $item[0] -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o ("artifacts/xml-feeds-c/" + $item[1])
    if ($LASTEXITCODE) { throw 'Publish failed' }
}
$worker = (Resolve-Path artifacts/xml-feeds-c/worker/RadimHub.XmlWorker.exe).Path
$tests = './artifacts/xml-feeds-c/tests/RadimHub.XmlFeeds.Tests.exe'
& $tests mapping $worker
if ($LASTEXITCODE) { throw 'Mapping checks failed' }
foreach ($size in 50000000,600000000) {
    & $tests mapping-bench $worker $size
    if ($LASTEXITCODE) { throw "Mapping benchmark failed at $size" }
}
```
