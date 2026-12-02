# XML Feed Explorer – fáze B

Výchozí revize df3ecea08d746d6e696b3965087397f8c1c580dd. Nové komponenty RadimHub.XmlFeeds a RadimHub.XmlWorker mají samostatné verze 0.1.0. Hostitel předává absolutní lokální datový kořen a absolutní cestu k důvěryhodnému workeru. Výsledek akvizice označuje ověřené XML. Aktivní generaci indexu zavede pozdější etapa.

## Veřejné API

| Rozhraní | Použití |
|---|---|
| FeedCatalog | Konstruktor otevře nebo inicializuje katalog. SaveFeed/SaveGroup uloží definici podle UUID. Load vrací definici, revizi, poslední výsledek, čas pokusu a poslední úspěšnou akvizici. LoadGroups, RemoveFeed a RemoveGroup pracují s týmž katalogem. |
| Feed a Source | Volající přidělí stabilní UUID, upravuje definici pod stejným ID. Name, Description, Enabled, Fallback a UpdateIntervalMinutes popisují feed. Pořadí pole Sources určuje prioritu. Groups může být prázdné. Změna definice atomicky zneplatní HTTP validátory daného feedu. |
| Select | Jeden identifikátor, kolekce identifikátorů, skupiny a all lze kombinovat. Výstup je stabilně seřazená množina UUID. Výběr zahrnuje také neaktivní definice, AcquireAsync neaktivní feed odmítne. |
| Export / Import | Verzovaný JSON obsahuje definice, priority, interval a skupiny. Import kontroluje verzi, velikost (4 miliony znaků), neznámá pole a reference. Potvrzené sloučení podle UUID je jediná transakce. Import zachovává existující poslední úspěch, vynechá vazbu na secret a zneplatní validátory měněných definic. |
| SecretVault.Store | Vrací UUID nové neměnné obálky DPAPI CurrentUser. Pole SourceSecret nesou Basic jméno/heslo, bearer token, případně neveřejnou cestu a query URL. Do Source.Location ukládat jen veřejnou část. PrivateQuery vybere doplnění neveřejné cesty nebo query z obálky. HTTP userinfo, fragment a přímo uložená query nejsou povoleny. |
| FeedAcquirer.AcquireAsync | Přijímá UUID, callback průběhu a token. Vrací SourceId, hash, velikost, počty uzlů/cest, čas získání, dostupný čas modifikace zdroje, důvod fallbacku a příznak 304. Běžná diagnostika používá pevné kódy. |
| OpenSnapshotAsync / RecoverAsync | Otevření podle katalogového hashe ověří délku a obsah stejného otevřeného handle, vrátí jej na začátek a předá vlastnictví volajícímu. Recovery získá exkluzivní lease a obnoví přerušené pokusy. Běží také před akvizicí. |
| WorkerClient.AnalyzeAsync | Pro stabilní stream na pracovní hranici zašle bajty do omezeného procesu. Výsledek obsahuje ověřený hash, počet bajtů, uzlů a cest. Vstupní stream zůstává volajícímu. |

```csharp
var catalog = new FeedCatalog(moduleDataDirectory);
var source = new Source(Guid.NewGuid(), SourceKind.File, absoluteXmlPath);
var feed = new Feed(Guid.NewGuid(), "Vstup", [source], []);
catalog.SaveFeed(feed);
var acquirer = new FeedAcquirer(catalog, new WorkerClient(installedWorkerExe));
var acquired = await acquirer.AcquireAsync(feed.Id, cancellation: token);
using var xml = await acquirer.OpenSnapshotAsync(acquired.Hash, token);
```

## Zdroje a bezpečnost přenosu

- Souborový adaptér drží vstup během kopie otevřený se sdílením pouze pro čtení. Porovná velikost, počet získaných bajtů a čas před/po. Pro UNC nebo namapovaný síťový disk požaduje TrustNetwork a znovu přečte původní cestu a srovná SHA s kopií. Výpadek či nestabilita zneplatní pokus. Síťové ovladače mohou zdržet synchronní otevření nebo enumeraci. Bajty ve stagingu se vždy validují samostatně.
- Folder vyhledá běžné soubory v jedné složce při každé akvizici. Výchozí vzor je *.xml, výchozí volba nejnovější LastWriteTimeUtc. OldestFirst obrátí směr času. Při shodě vyhraje nejmenší jméno podle ordinal porovnání. Reparse pointy jsou odmítnuty nebo přeskočeny. Služba neinstaluje trvalý watcher ani plánovač.
- HTTP čte odpověď postupně. Ověřuje dostupný Content-Length, počet bajtů, čas připojení, hlaviček, nečinnosti těla a celého pokusu. Zpracovává 200, podmíněné 304 a nejvýše pět redirectů 301/302/303/307/308. ETag a Last-Modified patří ke konkrétnímu SourceId, hashi koncového URI a ověřenému snapshotu. Před odesláním podmínky ověří lokální obsah proti hashi. Chybějící nebo poškozený objekt vyvolá nepodmíněnou akvizici. Po 304 znovu ověří lokální XML ve workeru.
- Každý jiný origin musí být explicitně v RedirectOrigins. Po změně originu se Authorization už v řetězci nepřidá. Přenos citlivé adresy mezi originy je zakázán. TLS používá systémové ověření jména a certifikátu. Bez TrustNetwork se socket připojí jen na předem zkontrolovanou IP získanou z DNS. Přímé připojení se obejde bez systémového proxy, cookies i integrovaného přihlášení. Konkrétní povolený veřejný HTTP zdroj musí mít PublicHttp a nesmí používat tajemství. Politika síťových rozsahů je konzervativní. Firemní směrování a schválení konkrétního originu zůstává odpovědností správce. [IANA IPv4](https://www.iana.org/assignments/iana-ipv4-special-registry/) · [IANA IPv6](https://www.iana.org/assignments/iana-ipv6-special-registry/)
- Fallback zkouší další povolený zdroj v pořadí. Zaznamená první bezpečný důvod přechodu a skutečné SourceId. Čas modifikace je volitelná informace od vybraného zdroje. Pořadí zdrojů neurčuje stáří obsahu.
- Archiv je explicitní vrstva nad kterýmkoli adaptérem. ZIP musí být standardní jednosvazkový archiv s omezeným centrálním adresářem (4 MiB). Před načtením položek se zkontroluje počet, délky a hranice adresáře. Bez Entry musí existovat právě jedna položka s příponou XML. Jméno Entry je klíč pro přesné porovnání, nikdy cílová cesta na disku. Vybraná položka se ověří podle rozbalené délky a CRC32. GZIP podporuje jeden člen, hlavičku do 64 KiB, ověřuje ukončení DEFLATE, CRC32, ISIZE a přesný konec souboru. Vnořený archiv je odmítnut. ZIP64, vícesvazkové a šifrované archivy a spojování GZIP členů jsou mimo rozsah B.
- Výchozí AcquisitionLimits povolují 2 GiB vstupních a 2 GiB rozbalených bajtů, poměr 200 a 256 ZIP položek. Časy činí 15 s pro připojení, 30 s pro nečinnost, 5 minut pro worker a 15 minut pro celý pokus. Zápis cizího procesu do privátního datového kořene je mimo model důvěry.

## B-01 – procesní hranice

Samostatný self-contained win-x64 apphost v src/RadimHub.XmlWorker závisí pouze na XmlProcessing a runtime. Host spustí důvěryhodnou binárku bez argumentů s přesměrovanými pipe a vyčištěným prostředím, ponechá SystemRoot. Nastaví Windows Job Object s PROCESS_MEMORY (výchozích 256 MiB committed memory) a KILL_ON_JOB_CLOSE a přiřadí proces. Teprve potom zpřístupní první bajt vstupu. Selhání přiřazení ukončí dítě a přeruší validaci.

RHB1 začíná 4 bajty verze, náhodnou 16bajtovou výzvou a 8bajtovým limitem délky (little endian). Následují původní bajty XML do EOF. Host je současně hashuje. Odpověď vrací verzi a výzvu, jeden délkový bajt a nejvýše 192 bajtů UTF-8 náhledu jména kořene. Pevný závěr má 52 bajtů (SHA-256, počet bajtů, uzlů, cest). Host kontroluje délky, UTF-8, XML název, rozsahy, EOF, úspěšný exit a identitu. Plný profil a XML hodnoty neopouštějí worker. Náhled je předběžný a může obsahovat neveřejný název; nelogovat ho.

Psaní a čtení probíhají souběžně. Timeout či cancellation zavřou job, host vyčká na skutečný exit a dokončení obou operací. Nezávislá paměťová kvóta funguje i při načítání jednoho obřího tokenu. Job omezuje prostředky a životnost procesu. Proces běží pod totožným účtem a neposkytuje izolaci práv k souborům nebo síti. Worker sám používá pouze standardní vstup/výstup a externí XML resolver je vypnutý.

## Měření a závěr

| XML (MB) | Staging (s) | Worker, SHA a IPC (s) | Zveřejnění a commit (s) | Celkem (s) | Maximum RAM hostitele (MB) |
|---:|---:|---:|---:|---:|---:|
| 50 | 0,75 | 1,32 | 0,17 | 2,24 | 52,9 |
| 600 | 11,18 | 16,43 | 0,18 | 27,79 | 49,2 |
| 1 000 | 14,84 | 29,69 | 0,24 | 44,77 | 50,2 |

Po registraci důvěryhodné mapované jednotky ukládá katalog rozlišenou UNC cestu. Pozdější přemapování písmena disku tak nemění uložený síťový cíl. Akviziční adaptér odmítne původně lokální cestu, která se mezitím stala síťovou jednotkou. Živý SMB server nebyl na testovacím stroji k dispozici.

Čas stagingu zahrnuje otevření katalogu pokusu, lokální kopii a flush. Validace zahrnuje spuštění workeru, obousměrné IPC, dva výpočty SHA-256 a analýzu XML. Zveřejnění zahrnuje přesun do cache a commit metadat. Jde o nová měření produkční cestou. [Metodika](evidence/xml-feed-explorer-phase-b/README.md) · [Data](evidence/xml-feed-explorer-phase-b/results.jsonl) · [Kontroly](evidence/xml-feed-explorer-phase-b/checks.txt)

Po nezávislém review je připraven vstup pro fázi C přes neměnný snapshot a jeho UUID feedu/SHA. Mapování musí rozlišit přímý text od XPath string-value. Ověření skutečného SMB prostředí, správa retence sdílených snapshotů a klíčů, plánování a napojení UI jsou další integrační práce. Verze nových komponent jsou samostatné. Současným modulům ani XmlProcessing nevzniká důvod k vydání. [Datový model a zotavení](XML_FEED_STORAGE.md) · [Roadmapa](XML_FEED_EXPLORER_PLAN.md)
