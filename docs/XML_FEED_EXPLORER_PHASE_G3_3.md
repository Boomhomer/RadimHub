# G3.3 · Historie produktových hodnot

V části **Analýza → Historie hodnot** jsou dvě pracovní plochy.

- **Dvě generace** používají stejný výběr generací, identifikační klíč a připnutou relaci jako Historie sortimentu. Vyberte až 12 sémantických polí. Globální filtry zobrazují změněné hodnoty, nejisté hodnoty nebo všechny identity. Dvojklik na identitu ukáže hodnoty a dostupné členy. Důkazy změny zobrazují obě generace, akvizice, mapovací revize, původní i interpretované hodnoty a konkrétní indexované záznamy.
- **Časová historie produktu** přijímá přesný klíč až ze čtyř částí, období, až čtyři feedy a sledovaná pole. Akce **Historie produktu…** ve Vyhledávání umí převzít jednoznačný původní GTIN a výslovně nabídne feed otevřeného záznamu.

## Význam změny

Stejné sémantické GUID odkazuje na definici významu pole. Relace kontroluje historickou definici, cestu, selektor, násobnost i pravidla transformace. Ve výsledku je doložená zdrojová změna, změna interpretace, souběžná změna, nejistá příčina nebo nesrovnatelnost. Shodný hash zdroje a změněná interpretace s doloženými vstupy umožní zobrazit opravu mapování. Různé hashe se shodným původním textem mohou skrývat změnu kontextu. Pokud ji nelze doložit, příčina je označena jako nejistá.

Porovnání využívá G1.1 a rozlišuje chybějící, prázdné, neindexované, neúplné a nejednoznačné hodnoty. Číselný rozdíl používá desetinnou aritmetiku a výchozí generaci jako základ relativního rozdílu. U nuly zůstává procento neurčeno. Absolutní a relativní tolerance se používají v interpretovaném číselném režimu. Více hodnot lze porovnávat v pořadí nebo jako množinu. Nula skladového množství se zobrazuje samostatně od chybějícího množství a od stavu přítomnosti produktu.

Fyzikální hodnoty využívají společný důkaz jednotky G1.1 a G2.1 spolu s doloženou verzí interpretace. Historické, předpokládané, výchozí a přepsané jednotky lze výslovně povolit jako podmíněné. Jednotlivé hodnoty nesou vlastní provenanci.

Každý druh ceny zůstává samostatným polem. Srovnání respektuje měnu, daňový základ a množstevní základ. Uživatel může zadat základy použitelné při chybějícím údaji. Takové výsledky mají značku podmíněnosti. Při změně cenového základu vznikne samostatný úsek s vlastními hodnotami minima, maxima a poslední známé ceny. Měny se nepřepočítávají.

## Čas a dostupná evidence

Chronologie vychází ze skutečné akvizice. V rámci jedné akvizice se vybírá aktivní generace, případně poslední stále dostupná dříve aktivovaná generace. Počet dalších generací je viditelný u akvizice. Konkrétní alternativní interpretaci téže akvizice lze otevřít v režimu **Dvě generace**. Kandidáty a Review lze v tomto režimu zahrnout výslovně.

Časová osa používá rozestupy mezi akvizicemi. Série zůstávají oddělené podle feedu. Graf používá jednotný kompatibilní cenový nebo jednotkový základ a odděluje úseky po mezeře, změně kontextu nebo změně mapování pole. Křížek označuje mezeru, dutý bod a přerušovaná linie podmíněný údaj. Textová a vícehodnotová pozorování jsou v tabulce. K dispozici jsou poznámky o první a poslední doložené přítomnosti, první doložené absenci a návratech.

Akvizice bez indexu, odstraněné generace a pokusy o aktualizaci jsou samostatné položky. Pokus Beze změny nevytvoří nové produktové pozorování. Zvolený interval může obsahovat neznámé období. Retence rozhoduje o budoucí dostupnosti historie. Pokud chybí XML snapshot, důkazy změny ukazují, že je stále možné otevřít dostupný indexový detail.

## Integrace a rozpočty

- **CompareHistory** rozšiřuje relaci G3.2 o volitelnou projekci hodnot. Ve společném **AnalyticalStore** drží jen vybraná pole, identitu, potřebný kontext a omezené důkazy. Porovnávání používá **ComparisonRules**. Všechny výsledky se skórují po dávkách bez kartézského párování produktů. **ReadChanges** sestavuje detail z materiálu téže relace.
- **OpenHistoryTimeline** plánuje nejvýše 32 akvizic rozdělených mezi vybrané feedy, nejvýše 32 samostatných pokusů na feed a 12 polí na pozorování. Neověřené přebytky jsou označené. Dotaz využívá **MembersByKey** tam, kde uložený klíč prokazatelně pokrývá přesnou konfiguraci, a **ValueField** pro hledání původní hodnoty. Případné ověřovací čtení končí po 2 048 záznamech na generaci a 8 192 za relaci. Větší nepokrytý rozsah může skončit stavem Neověřitelný. Čtení má 40 sekund celkového času a osm sekund pro bodový indexový dotaz.
- Párová relace omezuje vstup na 250 000 záznamů, 96 MiB účtovaného obsahu a dvě minuty. Skórování používá dávky po 64 skupinách a 30 sekund. Výstup nepřesáhne počet přijatých identit a viditelné stránky mají nejvýše 64 řádků. Sdílená dočasná databáze má SQLite limit 192 MiB a 4 MiB cache. Projekce jednoho záznamu má omezené seznamy a textový rozpočet. Bodová relace využívá malé paměťové výsledky a sdílená indexová těla.
- Piny se obnovují nezávisle na stránce i otevřeném modálním detailu. Zrušení přeruší databázové čtení. Ukončení relace nebo modulu počká na dokončení práce a uvolní zdroje. Výpočet běží v evidovaných úlohách Shellu.
- Schránka používá F5.1. Úplné nepodmíněné číselné buňky mají číselný typ. Podmíněná buňka nese čitelnou značku i při samostatném kopírování a využívá textový typ. Omezené hodnoty mají označení. Předvolby ukládají identifikační a sledovaná pole, pravidla, feedy, sloupce a rozložení. Produktové hodnoty a samotná hledaná identita zůstávají v paměti relace.

## Cílené měření a ověření

Na čtyřech syntetických generacích po 1 200 záznamech a třech sledovaných polích trvalo zpracování 2 400 párovaných záznamů **610,54 ms**, první stránka **5,35 ms**, další stránka **2,52 ms** a čtyřbodová historie jednoho produktu **178,00 ms**. Výsledek zahrnul 93 přidaných, 93 odebraných a šest nejednoznačných identit. Sledovaná pracovní sada procesu vzrostla ze 79 257 600 na 88 100 864 bajtů, pracovní databáze měla 3 432 448 bajtů a zrušení během sestavování výsledků se vrátilo za 250,54 ms včetně úklidu. Časy popisují jeden běh po vytvoření indexů, na lokálním Windows x64.

Scénář **g33** ověřuje mimo jiné přesná čísla, zvýšení i snížení ceny, nuly, cenu s předpokládaným základem, přesun mezi měnami a změnu daně, zásoby, texty, množinu, změny interpretace, mezery, návrat, retenci, oddělené feedy a neměnnou navigaci. Kombinovaný průchod je v evidenci etapy. Technické rozhodnutí o podpoře změněných významů zůstává konzervativní, zejména u starých indexů s chybějícími doklady.
