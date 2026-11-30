# XML Feed Explorer G1.1 · Konzistence analýzy

## G1-01 · Podmíněnost porovnání

Buňka samostatně nese původ a podmíněnost vlastní hodnoty a podmíněnost porovnání. Pokud alespoň jeden operand používá povolenou historickou, předpokládanou, výchozí nebo přepsanou jednotku či předpoklad ceny, je podmíněná i dvojice a výsledek pole. Deklarovaná jednotka druhého operandu si zachovává původ. Model výsledkové identity, detail, souhrn a globální filtry rozlišují podmíněná porovnání, doložené rozdíly a neúplnost.

## G1-02 · Skupinová tolerance

S referencí se porovnávají ostatní srovnatelné hodnoty proti referenci. Relativní procento je `100 × |a − b| / |reference|`. Při nulové referenci je procento nedostupné a rozhoduje absolutní tolerance.

Bez reference se porovnávají všechny vyhodnotitelné dvojice unikátních záznamů podle feedu v rámci stejného významu a cenového základu. Relativní procento je `100 × |a − b| / max(|a|, |b|)`. Je symetrické a nezávisí na pořadí zdrojů. Dvojice dvou nul je přesně shodná a procento se neuvádí. Pro každou skalární hodnotu detail zobrazuje nejvyšší absolutní a nejvyšší relativní rozdíl proti kompatibilním protějškům. Obě maxima mohou pocházet z různých dvojic. Rozsah u skalárních čísel ukazuje minimum, maximum a všechny zdroje shodných extrémů.

Posloupnosti se porovnávají po pozicích. Režim množiny nejprve vyřadí shodné hodnoty a seřadí položky, u čísel numericky. Délky musí souhlasit. Dvojice splní toleranci, pokud ji splní každá odpovídající položka absolutní nebo relativní mezí. Neshoda zůstává v detailu viditelná i pod tolerancí. Souhrn rozdílů počítá pole s alespoň jednou dvojicí mimo toleranci. Více záznamů jednoho feedu nemá automatického reprezentanta.

## G1-03 · Úplnost

Přehled zvlášť uvádí rozpočet vstupů a rozpočet sestavení výsledků. Nedočtený feed nemůže potvrdit shodu ani jedinečnost své dosud nalezené hodnoty. Ověřené absence v dokončeném feedu zůstávají platné. Ukončení sestavení přehledu ponechává již zapsané řádky s jejich skutečnou úplností. Globální filtr bez zjištěných rozdílů vyžaduje úplný a nepodmíněný řádek se dvěma nebo více feedy.

## G1-04 · Rušení a úklid

Materializace vstupů i výsledků pracuje po transakčních dávkách. SQLite progress handler přerušuje skutečnou práci při zrušení nebo časovém limitu. Po limitu se zachovají potvrzené dávky a statistiky vycházejí z jejich obsahu. Uživatelské zrušení se odlišuje od rozpočtového ukončení a technické chyby. Piny se obnovují nezávisle a uvolní se až po dokončení operace. Při následné chybě úklidu zůstává hlavní příčina zachována.

Dočasné databáze mají vyhrazený adresář `staging/analysis`, náhodnou identitu relace, uzamčené vlastnictví a identifikátor formátu SQLite. Úklid kontroluje nepřesměrovanou cestu, vlastnickou značku, identifikátor databáze a exkluzivní přístup. Aktivní relace i cizí soubory ponechá. Starší ploché soubory G1 bez vlastnické značky nemají dostatek důkazů pro automatický úklid.

## Ověření

Cílené `g11` používá malé syntetické generace a skutečný worker. Ověřuje podmíněnost měr i cen, zachování původu, permutaci feedů, znaménka, nulu, obě tolerance, posloupnost a množinu, vstupní a výsledkový limit, filtry a detail. Deterministické přerušení v SQLite a ukončený pomocný proces ověřují zrušení i úklid skutečné osiřelé databáze za přítomnosti aktivní relace. Přímé dopady v UI pokrývá kombinovaný průchod s G2. Jde o vývojové předání bez samostatného vydání komponent. [Kombinovaná evidence](evidence/xml-feed-explorer-phase-g2/README.md)
