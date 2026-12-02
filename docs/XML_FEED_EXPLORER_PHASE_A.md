# Fáze A – Universal XML Engine

Výchozím bodem je schválený commit c10e8913b26dd546c24d1473c37937c579cbd662. Před založením feature/xml-processing-engine souhlasila místní větev foundation s větví na origin a pracovní strom byl čistý.

RadimHub.XmlProcessing je samostatná knihovna net10.0 ve verzi 0.1.0 s vlastním changelogem. Nemá projektové ani balíčkové závislosti. XmlEngine zpracuje bajtový stream od aktuální pozice do EOF. DigestInput a BudgetNames hlídají vstup, hash a internování. StructureBuilder převádí XML události na statistiky, vzorky, kandidáty a stránku. XmlNavigation otevírá náhled podle hashe, kanonické cesty a pořadí. Veřejné datové typy, vlastnictví streamu, význam hodnot a limity popisuje [architektura](XML_PROCESSING_ARCHITECTURE.md).

## Nálezy review

| Nález | Vypořádání a důkaz |
|---|---|
| A-01, extrémní tokeny | Každý z pěti tokenů délky 1 Mi znaků (atribut, CDATA, komentář, jméno, URI v deklaraci) způsobil očekávanou diagnostiku až po přečtení celého krátkého obalového dokumentu. Před přidáním do aplikační tabulky lze odmítnout internování, nemůžeme ale omezit už provedenou alokaci XmlReaderu. Ověřen referenční worker na Windows s limitem 192 MiB committed memory, včetně odmítnutí alokace při parsování a vynuceného konce zablokovaného procesu. |
| A-02, rozpočet struktury | XmlNameTable hlídá jednotlivou délku, počet i součet délek při přidání. Internování cest má vlastní limit počtu a celkové délky kanonických klíčů. Test 10 000 unikátních jmen odděleně narazí na rozpočet počtu i znaků. Testy také odmítají nadlimitní hloubku, atributy, dokument, události a cesty. |
| A-03, navigace | Resolve ověřuje obsah celého streamu proti SHA-256. FindCached obsluhuje omezenou stránku vybraných výskytů bez dalšího I/O. Obě varianty vracejí stejné adresy a hodnoty na začátku, uprostřed i na konci všech šesti vstupů. Změněný obsah se stejnou cestou a pořadím je odmítnut. UTF-16 s BOM, změna vazby namespace a atributy xml:lang/space/base jsou v cíleném testu. |
| A-04, zrušení | Testy zruší dlouhý text během odběru bloku, strukturu při 500. výskytu, token-aware čekající stream během ReadAsync a vstup během načítání nadlimitního komentáře. Výsledkem je OperationCanceledException. Při ignorování tokenu nebo zpracování uvnitř parseru je poslední pojistkou ukončení workeru. |
| A-05, univerzálnost | Volající volí libovolnou kanonickou cestu. Testy pokrývají samostatný kořen, opakování pod některými rodiči, dva prefixy téhož URI, stejné jméno v různých URI, smíšený obsah, PI, komentáře a deklarace. Kandidátní záznam je doporučení založené na opakování sourozenců. Dokument bez kandidátů má profil i stránku. |

## Výkon na kvalifikačním stroji

| MB | Struktura | Záznamy | První záznam ms | Profil s | MB/s | Maximum procesu MB |
|---:|---|---:|---:|---:|---:|---:|
| 50 | dense | 47393 | 67,7 | 1,50 | 33,3 | 42,1 |
| 50 | sparse | 3045 | 38,8 | 0,70 | 71,2 | 42,6 |
| 600 | dense | 568720 | 48,3 | 5,81 | 103,3 | 42,2 |
| 600 | sparse | 36547 | 29,8 | 4,99 | 120,3 | 40,1 |
| 1000 | dense | 947867 | 26,8 | 11,43 | 87,5 | 40,1 |
| 1000 | sparse | 60912 | 41,8 | 8,13 | 123,0 | 44,9 |

| MB | Struktura | Příprava 3 záložek s | Replay začátek / střed / konec s | Cache začátek / střed / konec µs |
|---:|---|---:|---|---|
| 50 | dense | 0,53 | 0,35 / 0,34 / 0,34 | 0,136 / 0,489 / 0,086 |
| 50 | sparse | 0,53 | 0,48 / 0,33 / 0,30 | 2,378 / 0,343 / 0,428 |
| 600 | dense | 7,18 | 5,52 / 4,45 / 4,08 | 0,151 / 0,410 / 0,091 |
| 600 | sparse | 3,30 | 6,76 / 5,16 / 3,55 | 0,404 / 1,634 / 0,110 |
| 1000 | dense | 9,33 | 7,62 / 8,42 / 11,92 | 0,159 / 0,456 / 0,370 |
| 1000 | sparse | 7,70 | 5,89 / 5,24 / 6,02 | 0,149 / 0,571 / 0,105 |

Na 1GB vstupu ukázaly rozdíly ve struktuře dvě různé ceny. Hustá varianta vyžadovala přes 947 tisíc záznamů a profilování trvalo 11,43 s. Řidší varianta měla přibližně 61 tisíc záznamů a trvala 8,13 s. Při jednom replay řidšího vstupu se na pracovním vlákně postupně alokovalo přibližně 2,02 GB, zatímco maximum rezidentní paměti procesu za celý běh dosáhlo 44,9 MB. Dlouhé CDATA proto stojí za sledování i při přijatelné spotřebě rezidentní paměti. Lookup na již připravené stránce ve všech šesti bězích vykázal nula spravovaných bajtů na volání.

Příprava stránky zahrnuje celý průchod a podrží jen vybrané náhledy a profil. Pro neznámou pozici nebo samotné bajty uzlu potřebuje volající stále původní snapshot. Při ověřeném opakovaném přehrání se čas měří až po ověření hashe. Pořadí tedy samo neurčuje latenci. Hodnota čtecí pozice pod XmlReaderem se nepoužívá. [Podmínky, paměťová metodika a reprodukce](evidence/xml-feed-explorer-phase-a/README.md) · [Všechny časy, SHA a alokace](evidence/xml-feed-explorer-phase-a/results.jsonl)

## Rozsah změny a rozhodnutí

- V řešení přibyly pouze reference na dva nové projekty. Produkční projekt obsahuje csproj, CHANGELOG.md, Input.cs, Model.cs, StructureBuilder.cs a XmlEngine.cs. Testovací projekt obsahuje csproj, Program.cs, Tests.cs, Worker.cs a Qualification.cs.
- Dokumentace zahrnuje tuto zprávu, změnu XML_PROCESSING_ARCHITECTURE.md a složku evidence/xml-feed-explorer-phase-a (README.md, checks.txt, results.jsonl).
- Release build a cílený spustitelný test jsou přímými konzumenty nové knihovny. Sedm skupin testů a tři scénáře workeru prošly. Existující komponenty nezískaly referenci na XML engine. Jejich testy, SQLite benchmarky, distribuce a vizuální kontrola se proto neopakovaly. Nová samostatná verze přísluší pouze knihovně. [Výstup kontrol](evidence/xml-feed-explorer-phase-a/checks.txt)
- **Připravenost pro B:** po nezávislém review lze zahájit adaptéry zdrojů a správu stabilních snapshotů. Produkční napojení workeru, předání omezeného výsledku přes IPC a odpovědnost za timeout musí být součástí integračního návrhu před zpracováním nedůvěryhodného zdroje. Pro okamžitý náhodný přístup k libovolnému kompletnímu záznamu by bylo nutné další persistentní úložiště. Fáze A poskytuje omezený náhled a úplný proud událostí. Měření z jednoho komprimovaného svazku jsou podkladem k review, nikoliv produkční SLA.
