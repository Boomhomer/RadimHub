# Kvalifikace indexu a vyhledávání D

Měření proběhla 28. listopadu 2026 na Windows 11 Pro x64 build 26200, Intel Core i7-10510U, 8 logických CPU, přibližně 16 GiB RAM a lokální SATA HDD WDC WD10SPZX-08Z10. Databáze na NTFS měly atribut Compressed. Uvedené velikosti jsou logické bajty. Použito Release self-contained win-x64, .NET SDK 10.0.403 a uzamčené závislosti projektu. Souběžná aktivita vývojového stroje zahrnovala i cílené kontroly. [Jednotlivé vzorky v JSON](results.json) · [Výstup kontrol a plány SQL](checks.txt)

## Indexace a přenos

| Metrika | 50 MB | 600 MB |
|---|---:|---:|
| Vstup XML v bajtech | 50 000 000 | 600 000 000 |
| Produktové záznamy + uzlový kořen | 83 333 + 1 | 999 999 + 1 |
| Počet hodnot | 166 666 | 1 999 998 |
| Doba BuildAsync | 41,011 s | 453,018 s |
| Celková rychlost indexace | 1,22 MB/s | 1,32 MB/s |
| Záznamy / hodnoty za sekundu | 2 032 / 4 064 | 2 207 / 4 415 |
| Extrakce workeru včetně zápisu do IPC | 37,806 s | 446,480 s |
| Propustnost této extrakce | 1,32 MB/s | 1,34 MB/s |
| Čas uvnitř zápisu rámců včetně čekání | 35,623 s | 429,972 s |
| Rámcované bajty / počet rámců | 104 577 836 / 83 357 | 1 264 911 348 / 1 000 089 |
| Špičkový working set hostitele / workeru | 86 384 640 / 56 274 944 B | 86 761 472 / 52 457 472 B |
| Výsledná databáze včetně katalogu | 147 959 808 B | 1 779 068 928 B |
| Největší WAL zjištěný na hranici dávky | 4 935 792 B | 13 151 072 B |
| Počet staging transakcí zapisovače | 163 | 1 954 |
| Aktivace | 106,8 ms | 144,4 ms |

Každý fixture má přesnou desetinnou velikost, pevnou šířku produktového záznamu 600 B, osmimístný textový kód, český název s unikátním tokenem a vyplněné tělo. Selektivní režim indexuje kód a název. Detail nese také tělo. Generování a vstupní akvizice předcházejí měřené BuildAsync. Doba zahrnuje otevření a kontrolu snapshotu, staging, validaci a Ready. Měření extrakce zahrnuje backpressure během zápisu. Rozdíl naměřených časů není měřením CPU parseru. Peak hostitele pokrývá celý proces včetně generátoru a akvizice. Peak workeru pochází z indexačního procesu. Samostatný 1GB vstup by pro vyhodnocení IPC ani škálování hledání nepřidal další požadovaný scénář.

600MB relace přenesla 1 206,3 MiB včetně hlaviček rámců. Oproti menšímu běhu vzrostl objem přenosu přibližně 12,1krát a špička hostitele o 376 832 B. Konstrukční meze fronty, zprávy, dávky a počtu cest doplňují tato dvě pozorování. Výsledky platí pro syntetický hustý feed a uvedenou konfiguraci.

Při pilotním 50MB běhu měla tabulka detailů WITHOUT ROWID a výsledná DB 422 821 888 B. Změna na řádkovou tabulku se samostatným klíčem (g, ordinal) snížila velikost na 147 959 808 B. První rozpracovaný 600MB pilot byl při změně uložení ukončen. Tabulka výše používá dva dokončené běhy s výsledným uložením, vypnutým cache_spill, měřením WAL a kontrolou počtu FTS položek před Ready. Následné změny ošetřily chybové větve, zrušení, zachování metadat po smazání a volby vyhledávání. Formát úspěšně zapsaných záznamů, výběr hodnot, dávky, worker, ověření Ready i balíčky měřených běhů jsou shodné. Funkční scénáře chyb a odstranění se ověřily samostatně.

## Latence vyhledávání

| Operace | 50 MB první | warm medián | warm p95 | 600 MB první | warm medián | warm p95 |
|---|---:|---:|---:|---:|---:|---:|
| Přesný kód | 22,32 | 2,60 | 3,70 | 23,62 | 2,91 | 3,82 |
| Slova | 5,33 | 3,28 | 4,54 | 5,05 | 3,72 | 5,18 |
| Detail | 118,16 | 2,88 | 3,64 | 29,65 | 3,04 | 4,30 |
| Bulk 100 | 21,96 | 3,41 | 3,96 | 13,58 | 4,21 | 4,35 |
| Bulk 1 000 | 14,78 | 15,01 | 217,52 | 21,46 | 20,22 | 38,77 |
| Bulk 10 000 | 368,99 | 105,96 | 119,18 | 144,13 | 135,18 | 160,32 |

Měření otevírá skutečnou připnutou relaci v novém procesu nad již vytvořenou DB. Jednotkou je ms od volání API po ověřitelný výsledek. První dotaz označuje první volání dané operace v relaci. Systémová souborová cache se nevyprázdňuje. U jednotlivých hledání a detailu následuje 26 vzorků, u bulk šest. Warm medián je aritmetický střed prostředních hodnot u sudého počtu. p95 používá nejbližší vyšší pořadí, u šesti vzorků je to nejpomalejší vzorek. Každá dávka ověřuje všechny očekávané shody. Pozice pro detail obsahují první, prostřední a poslední produkt i deterministicky rozložené další záznamy. Fulltext v hlavní sérii kombinuje společné slovo bez diakritiky s různým unikátním názvem modelu.

Doplňková série měřila prázdnou přesnou hodnotu, chybějící kód, oba druhy prefixu a velmi častou frázi. Na milionu záznamů trvala stránka 25 výskytů fráze „česká řada“ 2,24–2,47 s. Řazení četných shod podle relevance má měřitelnou cenu. Úvodní otevření tohoto katalogu včetně předepsaných kontrol SQLite trvalo 9,10 s, vytvoření připnuté relace 237 ms. U 50 MB to bylo 1,49 s a 1,87 s. Otevření katalogu a trvalý zápis pinu jsou samostatné náklady vůči latenci běžného dotazu v již otevřené relaci. Jednotlivé časy pro všechny sondy obsahuje JSON.

## Dávkování, selhání a plány dotazů

Na stejných 4 096 produktových záznamech trvalo Full bez trigramu při limitu 64 zpráv 5,303 s a 65 transakcí. Při 512 zprávách klesl čas na 1,949 s a 9 transakcí. Obě DB měly 3 444 736 B. S trigramem měla DB 3 907 584 B, tedy o 462 848 B a 13,4 % více, a sestavení trvalo 2,222 s. Šlo o jednotlivá měření v čerstvých katalozích. Proto je trigram volitelný a výchozí dávka 512 zpráv má další mez podle velikosti.

| Scénář | Ověřený výsledek |
|---|---|
| Režimy, identity a navigace | Čtyři režimy, uzlová identita bez record selectoru, stránkování struktur, dlouhý omezený detail, vícenásobná pole a pořadí smíšeného obsahu. |
| Dotazy | Přední nuly, česká diakritika, slova, fráze, prefix tokenu a hodnoty, substring, zamítnutí krátkého substringu, metaznaky SQL/FTS jako literály. |
| Rozsah a bulk | Překryv skupiny a feedu, duplicity v jednom i ve dvou feedech, opakovaný vstup, nepokrytá cesta/kategorie, zrušené hledání a pořadí odpovědí. |
| Publikace | Soukromý Building i Ready, chybné identity, rollback zrušené aktivace, nekompatibilní revize, konzistentní další stránka i otevření starého detailu po aktivaci. |
| Lease a úklid | Aktivní generace a živé připnutí blokují úklid. Ukončení samostatného procesu ponechá lease do expirace. Po odstranění dat zůstávají metadata pokusu. |
| Protokol | Nezávislý hostitelský hash odmítne odpověď ke stejně dlouhému jinému vstupu. Uříznutý poslední rámec odmítne i celá služba. Zpomalení spotřebitele, timeout plné fronty a zrušení s osmi čekajícími zprávami používají skutečný proces. |
| Obnova | Zabitý proces po viditelném staging commitu, nový katalog a RecoverIndex. Odděleně skutečný SQLITE_FULL přes max_page_count a kontrola předchozí aktivní generace i původního souboru. |
| Migrace | Kolize při DDL ve schématu 4 vrátí tabulky i user_version. Úspěšné opakování zachová shodný konfigurační export s historií, revizí i vazbami. Regrese mapping a c1 ověřují starší migrace a odmítnutí neznámého schématu. |
| EXPLAIN QUERY PLAN | ValueExact, ValueFolded, ValueCategory, ValueField, unikátní index cesty, složený klíč detailu a virtuální index FTS5. Konkrétní výstup SQLite je v checks.txt. |

Zrušení při plné IPC frontě včetně spojení procesu trvalo 27,3 ms. Zrušení během zpomaleného databázového zápisu včetně odstranění commitnutých dávek trvalo 1 794,1 ms. Recovery po zabití staging procesu trvalo 435,3 ms. V pilotním běhu vrátil Windows při uvolňování pinu těsně po zabití zapisovače přechodné SQLite IOERR. Uvolnění má nyní omezené opakování idempotentní transakce. Trvalá chyba zůstává viditelná a životnost opuštěného pinu omezuje jeho expirace. Test SQLITE_FULL simuluje vyčerpání dostupných stránek SQLite. Fyzické odpojení disku ani výpadek napájení součástí této kvalifikace nebyly.

## Reprodukce z kořene repozitáře

```powershell
$base = 'artifacts/xml-index'
$build = "$base/build"
foreach ($item in @(@('src/RadimHub.XmlWorker','worker'), @('tests/RadimHub.XmlFeeds.Tests','tests'))) {
    dotnet restore $item[0] -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
    if ($LASTEXITCODE) { throw 'Restore failed' }
    dotnet publish $item[0] -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o "$base/$($item[1])"
    if ($LASTEXITCODE) { throw 'Publish failed' }
}
$worker = (Resolve-Path "$base/worker/RadimHub.XmlWorker.exe").Path
$tester = (Resolve-Path "$base/tests/RadimHub.XmlFeeds.Tests.exe").Path
foreach ($test in 'index','mapping','c1') {
    & $tester $test $worker
    if ($LASTEXITCODE) { throw "Failed $test" }
}
foreach ($bytes in 50000000,600000000) {
    $runId = [guid]::NewGuid().ToString('N')
    & $tester index-bench-build $worker $bytes $runId
    if ($LASTEXITCODE) { throw 'Build benchmark failed' }
    & $tester index-bench-search $runId
    if ($LASTEXITCODE) { throw 'Search benchmark failed' }
    & $tester index-bench-distribution $runId
    if ($LASTEXITCODE) { throw 'Distribution benchmark failed' }
}
```

Výkonový fixture ponechá syntetický katalog pod artifacts/xml-index/runs/UUID pro následné čtecí testy. Ověřené strojové výsledky tohoto předání jsou v tomto adresáři evidence. Úplná regrese RadimHubu, spojení s UI, 1GB scénář a benchmarky předchozích etap se nespouštěly.
