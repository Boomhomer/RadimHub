# Evidence D1 – XML index a hledání

Nově naměřeno 28. 11. 2026 ve Windows x64, Release, self-contained, .NET SDK 10.0.403. Vyhledání `feed.db` včetně ignorovaných souborů pod `artifacts/` před zkouškou nenalezlo uloženou kvalifikační DB fáze D. D1 používá menší syntetický katalog o 13 639 680 B. Obsahuje 16 384 záznamů `r`, kořenový uzlový záznam, 8 192 textových identifikátorů a 32 768 hodnot. Dva sousední záznamy mají stejný osmimístný identifikátor a každý jej uvádí dvakrát. Zdroj, databázi a snapshoty po testu odstraní vlastník testovacího adresáře.

## Reprodukce

Z kořene existujícího repozitáře spusť následující PowerShell. Test nedostatku volné rezervy předpokládá na daném svazku méně než 1 TiB volného místa, což je nejvyšší povolená konfigurovatelná rezerva.

```powershell
$base = 'artifacts/xml-index-d1'
foreach ($project in 'src/RadimHub.XmlWorker','tests/RadimHub.XmlFeeds.Tests') {
    $name = Split-Path $project -Leaf
    dotnet publish $project -c Release -r win-x64 --self-contained -p:RestoreLockedMode=true --artifacts-path "$base/build" -o "$base/$name"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
foreach ($suite in 'd1','index-search','c1') {
    & "$base/RadimHub.XmlFeeds.Tests/RadimHub.XmlFeeds.Tests.exe" $suite "$base/RadimHub.XmlWorker/RadimHub.XmlWorker.exe"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
```

| Běh | Výsledek a pozorování |
|---|---|
| d1 · četnosti | Dva aliasy ve stejném sémantickém záznamu a dvě opakování dávají 4 původní výskyty, 1 záznam, RepeatedInRecord=true, MultipleInFeed=false. Druhý EAN nalezený ve dvou záznamech zapíná MultipleInFeed. Napříč dvěma feedy zůstávají dvojice (generace, ordinal) odlišné. Test ověřil pořadí opakovaných vstupů a úvodní nuly. |
| d1 · pokrytí | Neslučitelná kategorie a pole dávají Unknown. Kategorie se dvěma poli a jedním indexovaným polem zachovává Found, chybějící vstup je Unknown. Full má částečné pokrytí při žádosti o elementovou i samostatnou textovou cestu. |
| d1 · historie a selhání | Opakované a opožděné předání při exkluzivně otevřeném XML zachovalo identity a správné sousední přechody C1. Nekompatibilní pole je identifikováno pomocí UUID a RequiredMissing. Failed odmítl předání. Worker pro neukončené XML vrátil XmlRejected. SQLITE_FULL byl evidován jako technické selhání. |
| d1 · disk | Selektivní režim s dlouhým XML komentářem uspěl přes odhad 6 097 572 B a samostatný limit DB 1 048 576 B. Samostatně selhaly předpoklady pro rezervu svazku, kvótu adresáře a strop DB. Větší feed narazil na SQLite kód 13 a původní aktivní generace zůstala dostupná. Před následným úspěšným sestavením bylo 434 176 B na freelistu. |
| d1 · stránky a navigace | Limit 1 600 B vydal kompaktní nadlimitní výsledek a dvě kratší stránky v pořadí. Zrušené Next neposunulo klíč. ReadValue vrátil všech 15 003 znaků včetně diakritiky i po přepnutí generace a odmítl jiný ordinal. Samostatně ověřena vynechaná cesta, limit detailu, odmítnutí nadlimitní strukturální položky a pokračování od posledního PathId. |
| index-search | Čtyři režimy, FTS, trigram, prefix, literální vstupy, navázání kurzoru při výměně generace, aktivace/rollback, připnutí a ochrana před odstraněním. Migrace 4 → 5 i rollback zachovaly export konfigurace a historie. |
| c1 | Změny namespace a kardinality, série A/A/B/A/B, opožděná a opakovaná pozorování, revize po odstranění XML, záloha/obnova, konfliktní import a migrační regrese prošly. |

## Dávkové hledání

Každá velikost používá sedm deterministických seznamů hledaných kódů. Test kontroluje výsledek každého vstupu včetně absencí. První měření je uvedeno samostatně. Medián a p95 jsou ze zbývajících šesti běhů, p95 je při tomto počtu maximum. Dotaz používá připnutou relaci a filtr kanonické cesty EAN. Časy jsou v milisekundách.

| Vstupů | První | Medián | p95 |
|---:|---:|---:|---:|
| 100 | 6,815 | 7,845 | 12,569 |
| 1 000 | 30,874 | 32,848 | 74,009 |
| 10 000 | 332,864 | 202,107 | 270,774 |

`EXPLAIN QUERY PLAN` byl proveden nad stejným příkazem a parametry jako produkční Bulk. Pro přesnou i normalizovanou variantu mají ostatní kroky shodný tvar.

```text
MATERIALIZE perfeed
  SCAN w VIRTUAL TABLE INDEX 1:
  SEARCH pin USING PRIMARY KEY (session=?) LEFT-JOIN
  CORRELATED SCALAR SUBQUERY 2
    USE TEMP B-TREE FOR count(DISTINCT)
    SEARCH v USING INDEX ValueExact (g=? AND text=?)
    SEARCH p USING PRIMARY KEY (g=? AND path=?)
    LIST SUBQUERY 1
      SCAN json_each VIRTUAL TABLE INDEX 1:
      CREATE BLOOM FILTER
SCAN perfeed
USE TEMP B-TREE FOR GROUP BY
```

Normalizovaná varianta použila `SEARCH v USING INDEX ValueFolded (g=? AND folded=?)`. Pro každý pár vstupu a generace získá jeden indexovaný průchod oba počty. Distinct má cenu dočasného B-tree nad odpovídajícími ordinaly. Velikost dávky je nejvýše 512 vstupů a až 8 192 dvojic vstupu a připnuté generace. Vysoce četné hodnoty mohou stát více práce než kódy v tomto vzorku.

## Rozklad otevření katalogu

Časy v ms zahrnují na stejném procesu čtyři plné konstrukce nad čerstvě používanou DB a páté otevření v novém procesu. Všechny používaly aktuální schéma. Sloupec krátkého spojení měří samostatné otevření spojení přes ověřený katalog, SELECT 1 a uzavření bez pinu.

| Proces / běh | Cesty | SQLite open | Nastavení | Schéma | quick_check | foreign_key_check | Commit + WAL | Krátké spojení |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Stávající 1 | 0,826 | 1,011 | 2,851 | 0,097 | 131,831 | 68,451 | 0,094 | 9,933 |
| Stávající 2 | 0,834 | 0,349 | 3,547 | 0,169 | 334,576 | 120,388 | 0,160 | 5,707 |
| Stávající 3 | 0,767 | 0,344 | 3,389 | 0,135 | 180,013 | 101,635 | 0,125 | 9,495 |
| Stávající 4 | 1,995 | 0,861 | 5,025 | 0,112 | 125,036 | 75,590 | 0,111 | 4,547 |
| Nový proces | 90,992 | 98,310 | 4,286 | 14,052 | 112,436 | 58,413 | 1,405 | 5,505 |

Ve stávajícím procesu spotřebují nejvíce času plošné kontroly integrity a cizích klíčů. Nový proces přidává jednorázové náklady při prvním použití runtime, souborových API a poskytovatele SQLite. Windows mohl při všech pěti otevřeních znovu použít souborové stránky v OS cache. Studená cache po restartu stroje a přesný podíl fyzického I/O nebyly měřeny.

Z fáze D je převzat jediný historický součet pro milionový katalog, 9 098,699 ms na první otevření a samostatně 236,876 ms na pin. Původní záznam neobsahuje čas jednotlivých kontrol. D1 dokládá místo, kde čas vzniká na menším katalogu, a poskytuje instrumentaci pro případné pozdější měření většího katalogu. [Původní měření D](../xml-feed-explorer-phase-d/results.json)
