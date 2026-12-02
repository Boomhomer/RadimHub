# Kvalifikace aktualizačního enginu

Měřeno 28. 11. 2026 na Windows x64, Release self-contained, .NET SDK 10.0.403. Oba benchmarky používají syntetická XML o stejné struktuře, selektivní výběr kódu, ceny, názvu a opakované komponenty, Unicode FTS a trigram. Každý produkt poskytuje 19 indexovaných hodnot. U změn se mění ceny. Součástí scénáře je náhrada produktu a přeřazení ve vstupu. Pro každou řadu jsou zveřejněna jednotlivá měření. Čas ovlivňuje cache Windows i souběžná zátěž stroje.

## Menší katalog

1 000 produktů plus kořenový záznam, 6 004 013 B XML. Doba zápisu zahrnuje čekání na SQLite zapisovače a commit každé dávky. Celkový čas obsahuje akvizici, index a aktivaci. Doba retenčního úklidu je uvedena zvlášť. Skip běží přes veřejný UpdateScheduler. Ostatní řádky izolují akvizici, indexaci a aktivaci, aby kompletní a inkrementální sestavení používaly stejné výpočetní části.

| Scénář | Celkem (s) | Akvizice (s) | Index (s) | Detekce (ms) | Zápis (s) | Aktivace (ms) | Úklid (s) |
|---|---:|---:|---:|---:|---:|---:|---:|
| Kompletní | 8,318 | 1,420 | 6,777 | 0,09 | 4,360 | 121 | — |
| 0 % · Skip | 1,979 | 0,977 | 0 | — | 0 | — | — |
| 1 % | 3,036 | 1,020 | 1,770 | 8 | 0,501 | 246 | 1,501 |
| 10 % | 2,746 | 0,827 | 1,794 | 6 | 0,903 | 125 | 2,305 |
| 50 % | 6,472 | 1,450 | 4,883 | 15 | 3,515 | 139 | 4,600 |
| 100 % | 5,658 | 0,779 | 4,758 | 8 | 3,661 | 121 | — |

| Scénář | Zapsané hodnoty / FTS položky na strukturu | IPC (MB) | Použitý přírůstek DB (MB) | Špička WAL (MB) | Worker (MB) | Host (MB) | Hledání p95 (ms) |
|---|---:|---:|---:|---:|---:|---:|---:|
| Kompletní | 19 000 | 10,223 | 15,094 | 8,846 | 46,9 | 94,8 | — |
| 0 % · Skip | 0 | 0 | — | — | — | — | — |
| 1 % | 190 | 10,223 | 0,508 | 2,291 | 46,7 | 98,2 | 168 |
| 10 % | 1 900 | 10,223 | 1,823 | 4,314 | 47,0 | 98,2 | 103 |
| 50 % | 9 500 | 10,223 | 7,737 | 5,315 | 48,1 | 98,2 | 307 |
| 100 % | 19 000 | 10,223 | 15,417 | 8,483 | 48,1 | 103,1 | 249 |

WAL zahrnuje i práci předchozích transakcí a host uvádí špičku celého běhu. Každá zapsaná hodnota dostala jednu Unicode FTS a jednu trigramovou položku. Současné hledání opakovaně četlo připnutou předchozí generaci. V řádku 1 % uspělo 7 dotazů, v dalších řádcích 7, 16 a 16. Úspora zápisu činí při 1 % změn 99 %. Bod přechodu se v jednotlivých naměřených dobách mění s cenou commitů, existujícím WAL, náplní záznamů a stavem cache. Produkční pravidlo proto porovnává měřené náklady na hodnotu a detekci ze srovnatelných dokončených generací. V tomto vzorku odpovídá 7,6 ms detekce ceně zápisu přibližně 33 hodnot z plného běhu. Při 1 % změn se jich ušetřilo 18 810. Při 100 % změn je úspora nulová a pravidlo dává pro další srovnatelný běh přednost Full. Časy prvního plného běhu a pozdějšího běhu se zahřátým katalogem nelze použít k určení jediného procentního prahu.

## Velký katalog

Syntetický feed má 600 400 013 B, 100 000 produktů a 1,9 milionu potenciálně indexovaných hodnot s trigramem. První pokus režimu Full s výchozím časem nečinnosti skončil timeoutem. Tento čas se do srovnání nezapočítává. Pro škálování byl zvolen totožný selektivní výběr jako u menšího katalogu a čas nečinnosti/čekání na konzumenta 10 minut.

První inkrementální pokus nad ověřeným výchozím indexem odhalil nevhodný výběr plánu SQLite při hledání shodných otisků v pořadí. Původní plán použil PRIMARY KEY s podmínkou na generaci a ordinal. Finální příkaz používá `MembersByHash (g=? AND contentHash=? AND ordinal>?)` a `MatchedOrdinals (g=? AND contentHash=?)`. Cílená regrese ověřuje plán produkčního příkazu. Po ukončení pomalého procesu proběhla obnova soukromého stagingu a kvalifikační příkaz `updates-large-resume` použil tentýž ověřený výchozí katalog bez jeho kopie.

| Scénář | Celkem | Akvizice | Indexace | Hledání otisků | Zápis | Aktivace |
|---|---:|---:|---:|---:|---:|---:|
| Plné sestavení | 1 495,53 s | 32,86 s | 1 462,56 s | 4 ms | 1 423,93 s | 117 ms |
| Inkrementální 1 % | 384,60 s | 35,20 s | 349,04 s | 2,31 s | 319,25 s | 363 ms |

| Scénář | Nové hodnoty / postingy na strukturu | Přírůstek použitých stránek | Špička WAL | IPC | Špička host / worker |
|---|---:|---:|---:|---:|---:|
| Plné sestavení | 1 900 000 | 1 541,05 MB | 59,87 MB | 1 032,15 MB | 152,98 / 52,30 MB |
| Inkrementální 1 % | 19 000 | 48,29 MB | 6,89 MB | 1 032,15 MB | 93,22 / 52,32 MB |

Inkrementální běh použil 99 001 shodných členství včetně dvou přesunů. U 1 000 nových a 1 000 odebraných se bez KeyFields nerozlišovala změna identity produktu od změny obsahu. Všech 235 kontrolních dotazů nad připnutým předchůdcem uspělo s p95 960 ms. Aktivace uspěla a původní generace v tomto běhu zůstala připnutá, takže úklid jejího obsahu se neměřil. Bezpečný úklid je změřen na menším katalogu. Před inkrementálním měřením proběhla obnova nedokončených pokusů. Celkové časy zahrnují akvizici, indexaci a přepnutí, bez inicializace, obnovy a retenční údržby. Prostředí vykazovalo proměnlivou zátěž a různě zahřátou cache. Snížení zápisů má přímý doklad v počtech hodnot a postingů. Poměr časů přibližně 4,2× platí pro naměřenou indexační část.

## Reprodukce

Z kořene repozitáře použij produkční worker z odpovídajícího zdroje. Fixture vznikají uvnitř ignorovaných `artifacts/`.

```powershell
$base = 'artifacts/xml-updates'
foreach ($project in 'src/RadimHub.XmlWorker','tests/RadimHub.XmlFeeds.Tests') {
    $name = Split-Path $project -Leaf
    dotnet publish $project -c Release -r win-x64 --self-contained -p:RestoreLockedMode=true --artifacts-path "$base/build" -o "$base/$name"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
foreach ($suite in 'updates','update-recovery','index-search','d1','c1','mapping','b1','check','updates-bench','updates-large') {
    & "$base/RadimHub.XmlFeeds.Tests/RadimHub.XmlFeeds.Tests.exe" $suite "$base/RadimHub.XmlWorker/RadimHub.XmlWorker.exe"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
```

Zkouška `updates` ověřuje výběr skupiny, přepnutí strategie, původní akvizice, HTTP 304, ekvivalenci přesného/fulltextového/trigramového/dávkového hledání, vícehodnotové pole, přesuny, duplicity, chybějící klíče, kompozitní klíč, detail a pin, souběh se změnou konfigurace, zrušení, chybu mapování i cleanupu a export s místními souhlasy. `update-recovery` ukončí proces po potvrzeném inkrementálním zápisu, zkusí migraci s chybou DDL a následnou obnovu, injektuje chybu do transakce aktivace, zopakuje záměr retence před i po unlink a ověří automatické signály a retry. Regrese `index-search`, `d1` a `c1` ověřují změněné dotazy, migrace, kvóty a chronologii.
