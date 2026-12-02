# Persistentní index XML feedů

## Sestavení a publikace

`FeedIndex.BuildAsync(feed, definition, budgets, cancellation)` vrací `GenerationReport` až po ověření celé relace. V reportu jsou identity, počty, velikost přenosu, počet fyzických rámců, časy workeru, odhad a naměřené velikosti DB/WAL. Stav pokusů včetně bezpečného kódu chyby zpřístupňuje stránkované `FeedCatalog.GenerationHistory`. Následující příklad používá potvrzenou katalogovou revizi.

```csharp
var previous = catalog.ActiveGeneration(feedId);
var index = new FeedIndex(catalog, worker);
var built = await index.BuildAsync(feedId,
    new(IndexMode.Semantic, RevisionId: revisionId),
    new() { DiskBytes = 12L << 30, DatabaseBytes = 8L << 30 }, ct);
var observation = catalog.ObserveGeneration(built.Identity.GenerationId);
catalog.ActivateGeneration(built.Identity, previous, ct);

using var search = catalog.OpenSearch(new(Groups: [groupId]), new(Categories: ["sku"]));
var batch = search.Bulk(["000071", "000072"], cancellation: ct);
var cursor = search.Query("000071", new(PageSize: 25));
foreach (var hit in cursor.Next(ct))
{
    var detail = search.OpenDetail(hit.Identity, hit.Ordinal, ct);
}
```

`GenerationIdentity` obsahuje FeedId, GenerationId, AcquisitionId, SHA-256 a volitelné RevisionId. Starší akvizice mohou mít prázdné AcquisitionId. Každý běh připne poslední úspěšnou akvizici načtenou na začátku a otevře její ověřený soubor pro čtení se sdílením pouze pro čtenáře. Registrace stagingu a jednotlivé dávky jsou krátké transakce. Host ověří přenos, počty záznamů podle strukturální statistiky, existenci detailů, hodnot a počet FTS položek v přiděleném intervalu rowid. Nakonec potvrdí stav Ready. Nová akvizice může mezitím dokončit svůj běh. Aktivace staršího výsledku v takovém případě ohlásí konflikt.

| Režim | Obsah |
|---|---|
| Structural | Statistika všech cest a persistentní detail s lokátorem. Počet vyhledávatelných hodnot je nula. |
| Selective | Každý výskyt vybraných kanonických cest elementů s přímým textem, textových uzlů nebo atributů. Až 512 cest. |
| Semantic | Potvrzená revize stejného feedu, její RecordPath, FieldId, kategorie, politika násobnosti a transformace. Volitelný seznam Fields vybírá indexovaná pole. Kompatibilitou při jediném parsování procházejí všechna pole revize. |
| Full | Všechny povolené textové uzly a běžné atributy v rámci kvót. Odhad, volné místo a obě diskové kvóty se kontrolují také v tomto režimu. |

Kanonické cesty používají rozšířená jména z XmlProcessing. Pro zápis konkrétního feedu je poskytuje strukturální profil. Například `/Element:0:4:feed/Element:0:1:r/Attribute:0:4:code` označuje atribut code bez namespace. U Full a Selective tvoří jeden skalár celý obsah jednoho uzlu Text, CDATA, Whitespace nebo atributu. Bloky ReadValueChunk se spojí. Smíšený obsah `před<b/>po` má dvě přímé hodnoty v jejich pořadí. Element bez textového uzlu neposkytne textovou hodnotu. Prázdný atribut poskytne prázdný řetězec. Deklarace namespace, komentáře, PI a XML deklarace zůstávají ve strukturálních údajích. Textové uzly mimo dokumentový element nemají vlastní záznam. Text se indexuje pod cestou rodičovského elementu, výslovný selektivní výběr textové cesty může indexovat přímo ji. Sémantické pole používá pravidla Direct/StringValue z mapovací revize.

RecordPath seskupuje celý podstrom vybraného elementu. V nesémantických režimech dostane každý element vně těchto podstromů vlastní uzlový záznam. Bez RecordPath má vlastní záznam každý element, včetně jediného kořene dokumentu. Ordinal vzniká při dokončení záznamu. Dvojice cesty a pořadí výskytu odkazuje na tentýž element během celé životnosti generace. Duplicitní identifikátory i opakované hodnoty mají samostatné řádky. Původní a interpretované posloupnosti mapování se ukládají odděleně. Operace First, Last a Join mohou změnit počet interpretovaných hodnot. Vyhledávání používá původní hodnoty, dokud volající nezvolí Interpreted.

`FeedCatalog.ObserveGeneration(generationId)` předává dokončené strukturální statistiky existující evidenci C1. Ověří stav Ready, Active nebo Retired, algoritmus a počet cest. Vrací `IndexObservation` s identitou generace, `StructureSnapshot` (hash, algoritmus, úplnost) a u sémantického indexu výsledek kompatibility potvrzené revize. Explicitní volání lze zopakovat po pádu i pro starší akvizici. Pořadí historie určuje akvizice. Chyba indexace je dostupná přes `GenerationStatus.FailureKind`, bezpečný důvod přes `Diagnostic`. `IndexMappingException.FieldIssues` zachycuje diagnostiku při prvním nekompatibilním záznamu. Soukromý staging není podkladem pro dokončené pozorování.

## Schéma 5 a migrace na 6

Fáze E převádí vlastnictví detailů a hodnot do IndexBodies a vytváří členství Records. Následující tabulka zachycuje původní schéma 5. Sémantická podmnožina polí bez explicitního filtru má částečné pokrytí. Při stránkování značí SearchEnd.Maximum další dostupné shody za limitem a Exhausted skutečné vyčerpání. [Současný model a pořadí dotazů](XML_FEED_INCREMENTAL_INDEXING.md)

Migrace 4 → 5 vytváří pouze nové tabulky a indexy ve stávající transakci katalogu. Starší migrace na ni navazují. Všechny krátké transakce používají stejnou WAL databázi. JSON export verze 3 přenáší konfiguraci a volitelnou strukturální historii.

| Tabulka | Klíče, data a životnost |
|---|---|
| FeedGenerations | Interní celočíselné g, veřejné UUID, FK na feed, akvizici, snapshot a revizi, definice, algoritmus 1, rozpočty, časy, stav, vlastník, součty a bezpečný důvod selhání. Pokus a jeho staging mají společnou identitu. |
| GenerationPins | Session UUID, g a expirace podle UTC. FK chrání existenci generace. |
| StructurePaths | (g, path), unikátní (g, canonical), PathStatistics se jménem, namespace, druhem a statistikami. |
| Records | (g, ordinal), unikátní (g, path, occurrence), omezený detail jako UTF-8 JSON BLOB a příznak Limited. Samostatný řádkový B-tree nese tělo detailu. |
| IndexedValues | Rowid, FK na záznam a cestu téže generace, FieldId, kategorie, druh reprezentace, původní text dané reprezentace a NFC/ToUpperInvariant pro vyhledávání. Rostoucí rowid zachovává pořadí hodnot v záznamu. |
| ValueFTS, ValueTrigram | Contentless FTS5 s přímým DELETE. Rowid odpovídá IndexedValues.id. Obě struktury zapisuje stejná transakce jako hodnotu. Trigram má položky jen u generací s Trigram=true. |

Částečný unikátní index ActiveFeedGeneration určuje nejvýše jeden aktivní řádek na feed. Tím je stav Active zároveň jediným ukazatelem. FeedGeneration odkazuje na katalog, mapování a snapshot. Strukturální archiv ani audit neodkazují na Records nebo IndexedValues. Při změně Ready → Active se v jediné transakci ověří očekávaná předchozí generace, současná akvizice, hash, feed, verze algoritmu a totožnost potvrzené revize. Starý řádek přejde na Retired. Poslední kontrola cancellation probíhá před commitem.

```mermaid
stateDiagram-v2
    [*] --> Building
    Building --> Ready
    Building --> Failed
    Building --> Canceled
    Ready --> Active
    Active --> Retired
    Retired --> Deleting
    Ready --> Deleting
    Failed --> Deleting
    Canceled --> Deleting
    Deleting --> Deleted
```

## Vyhledávání a navigace

`OpenSearch` v jediné zapisovací transakci vybere sjednocení explicitních feedů, skupin a příznaku All. Připne i částečně použitelné generace. `MissingIndexes` proto může obsahovat feed, který současně figuruje v `Generations`. Úplné sémantické pokrytí vyžaduje průnik filtrů pole, kategorie a cesty, zastoupení všech požadovaných možností a indexaci všech odpovídajících polí revize. Generický index pokrývá původní skaláry na podporovaných cestách. U Selective rozhoduje také explicitní seznam cest. Full ukládá text pod elementovou cestou. Bez filtru se hledá v dostupných hodnotách. Pro substring volající otevírá relaci s requireTrigram.

| MatchMode | Význam |
|---|---|
| Exact | Binární shoda celé původní hodnoty nebo její normalizované varianty. SQL parametr je TEXT i u EAN a GTIN. |
| Prefix | Rozsah v B-tree od prefixu po jeho nejbližší vyšší hranici podle Unicode. |
| Words | Doslovné tokeny oddělené whitespace spojené AND. |
| Phrase | Jedna fráze FTS5. |
| WordPrefix | Každý zadaný výraz je prefix tokenu, výrazy jsou spojené AND. |
| Substring | Literální trigramová fráze a ověření přesného podřetězce. Minimum jsou tři Unicode skaláry. |

Režimy Words, Phrase a WordPrefix vyžadují CaseSensitive=false. Unicode61 s remove_diacritics 2 najde například „Žlutý kůň“ dotazem „zluty kun“. Přesné hledání i běžný prefix drží diakritiku. CaseSensitive=false používá invariantní velká písmena a NFC. Substring zachovává diakritiku a dovoluje obě politiky velikosti písmen. FTS dotaz se skládá z citovaných literálů s escapovanými uvozovkami. Uživatelské operátory, názvy polí a SQL text se nevkládají do příkazů.

Relevance rozlišuje celou normalizovanou hodnotu, začátek, souvislý výskyt a ostatní tokenové shody. Rovnost relevance rozlišuje generace, ordinal a fyzický rowid. Volba SearchOrder.ValueId řadí i fulltextové výsledky přímo podle rowid. Skóre je nezávislé na počtu dokumentů ostatních generací. `Query(...).Next()` posouvá kurzor podle posledního klíče vráceného výsledku. Každý kurzor používá jeden spotřebitel. Stránka má nejvýše 1 000 hodnot, celý kurzor nanejvýš milion. Časový rozpočet platí pro jednotlivé načtení stránky, standardně 15 s a nejvýše 5 minut. SQLite progress handler kontroluje deadline i uvnitř dotazu.

`SearchOptions.PageBytes` je standardně 1 MiB, povolený rozsah je 1 KiB až 16 MiB. Do rozpočtu výsledku se započte 512 B pro metadata, UTF-16 délka kategorie v bajtech a dvojnásobek uložených UTF-8 bajtů cesty a hodnoty. Řadicí dotaz předává délky. Text se načte až pro přijaté výsledky. První samostatně nadlimitní shoda si ponechá identitu a sloupce, které se vejdou (přednost má cesta). Prázdný řetězec s `ValueOmitted` nebo `PathOmitted` znamená celý vynechaný sloupec. `ReadValue(hit.Identity, hit.Ordinal, hit.ValueId, ct)` načte úplnou uloženou hodnotu v platné připnuté relaci. Volající pokračuje přes `Next()` až do `IsComplete` nebo prázdné stránky. Krátká stránka může skončit na objemovém limitu. Kurzor posune klíč jen o vydané řádky.

Bulk přijímá do 10 000 řetězců včetně opakování a až 4 miliony znaků celkem. Parametr JSON tvoří dočasnou relační tabulku přes json_each. Jediný připravený příkaz se provádí po dávkách, které omezují i počet souhrnů pro kombinace vstupů a generací. Každá vstupní pozice má vlastní výsledek. `Occurrences` (též `Matches`) počítá řádky hodnot a `UniqueRecords` různé dvojice `(GenerationId, Ordinal)`. `Feeds` počítá feedy se shodou. `MultipleInFeed` znamená alespoň dva odpovídající záznamy v některém feedu. `RepeatedInRecord` znamená více odpovídajících hodnot v některém záznamu včetně shody ve dvou mapovaných polích. Oba příznaky mohou platit zároveň. Bez produktového RecordPath označuje ordinal uzlový záznam XML. Součty u neúplného pokrytí jsou dolní meze. Found, NotFound a Unknown rozlišují skutečný nález, dokončenou absenci a nedokončené pokrytí. Jmenné shody a jejich detaily poskytne stránkovaný Exact nad stejnou relací. Chyba nebo zrušení vrací již přečtené položky a diagnózu neúplnosti.

`OpenNavigation` připíná i strukturální generace. `Structure` stránkuje podle PathId. `OpenNode` přeloží záznamovou cestu a occurrence na ordinal. `OpenDetail` načítá indexovaný BLOB a slovník použitých cest. Běžné otevření nepotřebuje snapshot číst ani parsovat. Detail představuje pořadí událostí s rozšířenými jmény, atributy, textem a CDATA. Uzlové detaily nesou odkazy na jednotlivé přímé potomky. Vybraný záznam obsahuje události svého podstromu. Rozpočet detailu je 8 192 jednotek včetně režie 24 jednotek na událost. Při dosažení limitu se uloží prefix s Limited=true. Úplná skalární hodnota může zůstat vyhledatelná i při omezeném detailu. Překročení samostatné kvóty indexované hodnoty nebo celého záznamu odmítne pokus. Pro takový vstup lze získat omezený detail strukturálním režimem nebo zúžit výběr indexovaných hodnot. Strukturální stránka má navíc výchozí rozpočet 4 MiB (1 KiB až 16 MiB). Pokračuje se od posledního vráceného PathId až do prázdné stránky. `StructurePageBudget` u prvního příliš velkého řádku dovoluje opakovat stejný dotaz s větším rozpočtem. `OpenDetail` a `OpenNode` účtují události, cestu i slovník použitých cest proti `detailBytes` (standardně 4 MiB, rozsah 1 KiB až 64 MiB). Překročení vrátí `DetailByteBudget`. Původní příznak `Limited` nadále popisuje omezení při extrakci.

Samostatné XML fragmenty by vyžadovaly přenos zděděných namespace a xml:lang, xml:space i xml:base, přesné vymezení rekonstrukce a případné další izolované parsování. Zvolená projekce slouží pro prohlížení struktury. Původní prefixy, zděděný jazyk a základy URI mimo hranici detailu se z ní nedají obecně reprodukovat. Přesné původní bajty drží snapshot. Export samostatného XML fragmentu by vyžadoval další implementaci.

## Životnost, limity a selhání

Výchozí lease čtenáře trvá 10 minut. Volající může zvolit 1 s až 24 hodin a před expirací použít Renew. Dispose uvolní databázové připnutí. Po pádu procesu se opuštěné lease mohou odstranit po vypršení. Úklid a otevření další relace vyřazují expirované řádky. Každý jednotlivý čtecí příkaz má vlastní krátkou transakci. Mezi stránkami ani během zobrazení detailu relace nedrží WAL snapshot. Při chybě SearchExpiredRepeatSearch musí volající otevřít novou relaci a zopakovat dotaz. Ta už může vracet novější generaci.

| Rozpočet RHI1 | Výchozí hodnota |
|---|---|
| Vstup / rámcovaný výstup | 2 GiB / 8 GiB, horní mez výstupu 64 GiB |
| Fyzické rámce / záznamy / hodnoty | 50 milionů / 10 milionů / 100 milionů |
| Paměť workeru / celkový čas | Windows Job Object 256 MiB / 2 hodiny |
| Čekání na zprávu / na místo ve frontě | 1 minuta / 1 minuta |
| Databáze / adresář library / volná rezerva | 24 GiB / 24 GiB / 128 MiB |
| Fyzický payload / logická zpráva / požadavek | 16 KiB / 1 MiB / 128 KiB |
| Fronta / dávka zápisu | 8 zpráv / 512 zpráv nebo 2 MiB plus poslední omezená zpráva |
| Generická hodnota / záznam | 65 536 znaků, 2 048 hodnot a 131 072 znakových jednotek včetně režie |
| Struktura | Nejvýše 8 192 cest, kvóty XmlEngine a dodatečná kontrola dekódovaných cest na straně hostitele |

Protokol RHI1 má 128bitovou náhodnou výzvu a samostatné konečné rozpočty. Zprávy nesou slovník cest, omezené záznamy, průběh, statistiky, bezpečný kód chyby nebo závěr. Kumulativní čítače bajtů a rámců jsou 64bitové. Předběžné záznamy jsou soukromé. Zpomalení SQL plní omezenou frontu a následně přibrzdí pipe workeru. Host nezávisle hashuje skutečně odeslané bajty. Před publikací kontroluje výzvu, velikost, hash, úplnost cesty a pořadí, počty, EOF a nulový exit. Při chybě uzavře job, počká na proces a spojí obě IPC úlohy. Standardní diagnostika obsahuje ID, časy, počty a bezpečné kódy. Hodnoty a XML patří do privátního katalogu a snapshotu.

Odhad je 2 MiB plus násobek velikosti snapshotu. Koeficient je 8 pro Structural, 10 pro Selective/Semantic a 16 pro Full. Trigram zdvojnásobí proměnnou složku. `EstimatedBytes` je orientační velikost nezávislá na kapacitě. `ReusableBytes` je aktuální `freelist_count × page_size` před stagingem. `EstimatedGrowthBytes` odečítá tyto stránky až do nuly. Samotný odhad již pokus neodmítá. Hustota krátkých uzlů, šířka řádků a opakování mohou skutečnou velikost významně změnit. Dávkový zapisovač průběžně měří soubory v library včetně DB a WAL, kontroluje volné místo a omezuje max_page_count. Před zápisem pod zapisovacím zámkem stanoví strop stránek podle velikosti stránky, samostatného limitu DB, zbývající kapacity adresáře a dostupného místa na svazku po odečtení povinné rezervy. Počítá také s kopií stránek ve WAL, hlavičkami a růstem SHM. SQLite používá paměťové dočasné tabulky a vypnuté vypisování špinavých stránek uprostřed zapisovací transakce. Kvóta se konzervativně vztahuje na celý sdílený katalog. Ostatní procesy mohou volný prostor průběžně spotřebovávat.

Jeden exkluzivní handle staging/index-writer.lock serializuje sestavení a jeho úklid pro katalog. Souběžný pokus o zápis může dostat chybu sdílení. `RecoverIndex` a začátek dalšího sestavení po získání handle označí opuštěný Building jako Failed/Interrupted. Úklid odstraňuje pouze data daného interního klíče po omezených dávkách. Failed a Canceled zachovávají metadata pokusu. `DeleteGeneration` dovoluje explicitní odstranění Ready, Retired, Failed nebo Canceled po kontrole pinů. Přechodný stav Deleting umožňuje dokončit úklid po restartu. Stav Deleted zachová identitu pokusu a původní počty i po odstranění posledního řádku indexu. Výslovné odstranění celého feedu odstraní jeho takto ukončené pokusy. Uvolněné stránky SQLite může znovu použít. Fyzické zmenšení databáze a automatická retence jsou samostatná provozní rozhodnutí. Zdrojové XML, snapshoty, mapování a audit tyto operace nemažou.
