# XML Feed Explorer F5 – vyhledávání a detail záznamu

Sekce **Vyhledávání** pracuje s aktivními indexy stejným způsobem pro produktové i ostatní XML dokumenty. Nabízí rozsah všech feedů, výběr jednotlivých feedů a skupin nebo jejich sjednocení. Nastavení modulu uchovává režim, rozsah, GUID cílového pole, volitelné sloupce a stav detailního panelu. Dotazy, shody a URL jsou součástí pracovní relace.

## Režimy a pokrytí

| Režim | Porovnání |
| --- | --- |
| Přesná shoda | Celá hodnota. Citlivost na velikost písmen je volitelná. |
| Začátek hodnoty | Prefix celé hodnoty. |
| Podřetězec | Nejméně tři znaky a aktivní trigramový index. |
| Fulltext | Všechna zadaná slova, fráze nebo začátky slov podle volby. FTS nerozlišuje velikost písmen. |

Způsob porovnání se volí samostatně od cíle. Cílem mohou být všechna dostupná pole, konkrétní sémantické GUID, kategorie nebo kanonická XML cesta s rozlišenými jmennými prostory. Lze vybrat původní nebo interpretované indexované hodnoty. EAN, GTIN, PN a SKU vstupují do dotazu jako text. Značku lze zvolit jako cílové pole. Kombinované filtrování záznamů podle jiné hodnoty a seznamy všech unikátních hodnot indexu vyžadují samostatnou práci s indexem.

`FeedCatalog.OpenSearch` vyhodnotí pokrytí ve stejné transakci jako připnutí generací. Detail pokrytí rozlišuje chybějící aktivní index nebo pole, strukturální či jinak nekompatibilní režim, omezenou množinu polí a chybějící trigramový index. Dále uvádí Review, novější snapshot a probíhající aktualizaci, pokud jsou doložené. Probíhající aktualizace dovoluje použít dosud platnou generaci. Počet vyhledaných hodnot odpovídá načteným stránkám. Počet různých záznamů je znám po vyčerpání dotazu v prohledané části. Dosažení limitu, zrušení, chyba a neúplné pokrytí zůstávají rozlišitelné.

## Výsledková relace a detail

`IndexSearch.Query` používá pokračování podle klíče. Předchozí stránku lze načíst z uloženého kurzoru nad stejnými připnutými generacemi. Tabulka načítá do 40 shod hodnot na stránku a dotaz zobrazuje do 10 000 shod. Volitelné sémantické sloupce používají jednu rozpočtově omezenou projekci za stránku a zobrazují první interpretovanou hodnotu příslušného GUID. Záhlaví řadí pouze načtenou stránku. Kopírování podporuje buňku, výběr buněk nebo řádků, aktuální stránku a identifikátory. TSV používá normalizovaný test rizikového prefixu z pravidel RadimHubu a omezuje výsledný text. Zpracování vloženého textu určuje cílová aplikace.

Každá shoda nese `GenerationIdentity`, ordinal záznamu a ID hodnoty. Piny mají tříminutovou platnost a aktivní plocha je obnovuje po 30 sekundách. Změna vstupů, ukončení relace nebo odchod ze sekce ruší související práci a uvolňuje piny. Při změně aktivních generací plocha nabízí nové hledání. Výsledky probíhající relace a jejich detaily zůstávají na původních generacích. Vypršení ochrany vyžaduje nový dotaz.

Detail čte omezené stránky indexovaných hodnot a metadat až po výběru výsledku přes `RecordValues`, `Origin` a `OpenDetail`. Historické a archivované definice používají své samostatné identifikátory. Původní a interpretované hodnoty jsou označené a opakované hodnoty mají vlastní řádky. Úplnou dostupnou hodnotu lze načíst přes `ReadValue`. Stav neindexovaných, chybějících a vynechaných hodnot vychází z revize, indexu a rozpočtu stránky.

Strom a XML se standardně rekonstruují z indexového výřezu. XML záložka umožňuje explicitně a zrušitelně načíst výskyt ze stejného snapshotu přes ověřeného workera nebo přejít do Prohlížeče XML na stejný hash, cestu a pořadí výskytu. I tento výstup je rekonstrukcí struktury. Nedostupnost původního snapshotu znamená chybu této akce. Panel Zdroj zobrazuje identitu a čas akvizice, hash, generaci, revizi a cesty dostupné pro danou shodu.

## Obrázky

Hlavní obrázek a galerie se vybírají podle GUID definic se správnou obrazovou kategorií. Síťový požadavek vyvolá tlačítko pro vybranou URL. Náhled a otevření obrázku ve větším okně používají stejnou veřejnou síťovou politiku. Kopírování původní URL je samostatná akce.

`ProductImageSource` používá kontrolovaný DNS-to-socket postup akvizice B1, veřejné HTTP a HTTPS na výchozích portech, kontrolu adres a redirectů na stejný origin, standardní TLS a klienta bez proxy, cookies a přihlašovacích údajů. HTTP URL s dotazem se odmítá. HTTPS URL může mít dotaz, který se v seznamu skryje. URL zůstávají mimo diagnostiku a úlohy Shellu. Přenos má limit 6 MiB a 16 sekund včetně připojení. Přijímá se PNG nebo JPEG s kontrolou formátu a rozměrů před dekódováním. Limit je 4 096 pixelů na stranu a osm milionů pixelů celkem. Na panel je jeden požadavek a jedna bitmapa v paměti. Změna záznamu nebo obrázku ruší rozpracované načtení a uvolňuje dočasné zdroje.

## Hromadné hledání

Vložte jeden identifikátor na řádek a vyberte textové pole. Normalizace oříznutím okrajů je explicitní volba. Relace používá původní `IndexSearch.Bulk` s limitem 10 000 vstupů, 2 048 znaků na identifikátor a čtyři miliony znaků souhrnně. Vyhodnocení může sdílet výsledky přesně shodných vstupů, uživatelská tabulka zachovává pořadí, původní text i duplicitní řádky. Počty vycházejí z různých záznamů a feedů. Výběr řádku otevře stránkované shody v téže připnuté relaci. Přerušené a nevyhodnocené řádky mají neznámé počty.

## Předání

Podrobnosti ověření, převzatá kvalifikace a snímky jsou v [evidenci F5](evidence/xml-feed-explorer-phase-f5/README.md). Spustitelné sestavení Windows x64 je v `artifacts/current/RadimHub.Shell.exe` s izolovaným XML workerem a přiloženým runtime. F5 je implementační etapa před nezávislým review a samostatné vydání nové verze se touto etapou nezahajuje.
