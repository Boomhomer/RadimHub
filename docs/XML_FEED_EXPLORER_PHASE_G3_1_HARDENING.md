# XML Feed Explorer – opravy G3.1

Dopad se vyhodnocuje zvlášť pro původní i novou kanonickou cestu. Detail revize uvádí oba výsledky a jejich pole. Výpočet zahrnuje revize obou pozorování, aktivní index, politiku a relevantní potvrzenou revizi a koncept. Možné přejmenování, přesun a kandidátní záznamová cesta samy o sobě nezakládají kritickou ztrátu vazby. Kritický dopad vyžaduje doložené odstranění potřebné cesty nebo přímý konflikt násobnosti.

Migrace 9 → 10 v katalogové transakci přepočítá klasifikaci událostí spojujících dvě různé cesty z existujících profilů a dostupných mapovacích kontextů. Klíč události a čas kontroly zůstávají zachované. Výpočet pracuje s uloženou evidencí.

Souhrn odděluje pozorování s akvizicí, starší přechody a jednotlivé rozdíly. Historický přechod používá skutečný feed, dvojici profilů a algoritmus. Chybějící čas a akvizice zůstávají nedoložené. Obě skupiny přechodů se počítají samostatně, protože starší záznamy neposkytují spolehlivou vazbu na konkrétní akvizici.

Vyhledávání funguje nad celým filtrem katalogu. Přijímá čitelnou cestu, části a názvy uzlů, atributy, rozvinutá jména s namespace URI i kanonické zápisy. Používá společný parser délkově kódované cesty. Kurzor, osmivteřinový limit a namespace-aware identita události zůstávají součástí dotazu.

Cílený scénář g31h kontroluje obě strany, konzervativní závažnost, migraci se zachováním kontroly, oddělené historické souhrny, čitelné a kanonické dotazy i přechod na další stránku. Přímé dopady v UI dokládá společný průchod historické analytiky.
