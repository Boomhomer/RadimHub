# XML Feed Explorer G1 · Porovnání feedů

Sekce **Analýza** porovnává skupiny záznamů se shodným klíčem. Rozsah je sjednocením vybraných feedů a skupin nebo zahrnuje všechny feedy. Referenční feed je volitelný a určuje základ porovnání. Nastavení, poloha příčky a sloupce se ukládají ve `workspace.json`. Analytické výsledky zůstávají v relaci.

## Identita a pokrytí

- Výchozí identita používá původní text sémantického pole EAN / GTIN. Lze zvolit PN / MPN, SKU, interní identifikátor, jiné textové pole nebo nejvýše čtyři složky v určeném pořadí. Pole identifikuje GUID. Interně je klíčem posloupnost řetězců v JSON, takže `AB + C` a `A + BC` nemohou kolidovat. Nuly, mezery a velikost písmen se zachovávají, dokud uživatel výslovně nezapne ořez nebo ignorování velikosti písmen.
- Opakovaná shodná hodnota v jednom záznamu tvoří jednu složku. Více odlišných hodnot, neúplná množina nebo chybějící složka znemožní přiřazení. Několik záznamů se stejným klíčem v jednom feedu zůstane v tabulce záznamů a takový feed nemá automatického zástupce pro porovnání hodnot. Shoda klíče sdružuje záznamy podle zadaného pravidla.
- Pokrytí vychází z připnuté definice indexu, konkrétní revize a skutečně indexovaných polí. Selektivní strukturální cesty samotné sémantická pole neposkytují. Částečná sémantická generace může umožnit porovnání přítomnosti i při chybějícím porovnávaném poli. Nejednoznačné či chybějící klíče omezují jistotu nepřítomnosti.
- Úplně prohledaná generace s použitelným klíčem u každého záznamu umožňuje potvrdit nepřítomnost v rozsahu této generace. Částečně prohledaná generace vrací nenalezeno v části. Bez použitelného indexu je přítomnost neověřitelná. Pokrytí zobrazuje starší snapshot, připraveného novějšího kandidáta nebo potřebu kontroly mapování, pokud je katalog eviduje.
- Souhrn rozlišuje vybrané a prohledané feedy, fyzické záznamy, použitelné klíče záznamů a unikátní skupiny identit. Výskyty v jednom či více feedech jsou pozorované výsledky. Potvrzené filtry vůči referenci vyžadují odpovídající úplnost příslušných feedů.

## Srovnatelnost a výsledky

- Výchozí jsou interpretované hodnoty. Původní znění je v detailu a lze je porovnat v samostatném textovém režimu. Posloupnost zachovává pořadí a násobnost. Explicitní režim množiny ignoruje pořadí a opakování. Omezená posloupnost zůstává neznámá. Textové stavy dostupnosti a URL se porovnávají tak, jak jsou indexované.
- Shoda významu vyžaduje stejné GUID a kompatibilní vazbu z historické revize. Následnická definice s jiným GUID se označí jako jiný význam. Detail rozlišuje chybění, prázdný řetězec, neindexovanou hodnotu, nejednoznačnost, nesrovnatelnost a neznámý stav.
- Pro fyzikální hodnotu ve výchozím režimu musí být k dispozici kompatibilní cíl a provenance s verzí interpretace F6.2. Výchozí porovnání přijímá deklarovanou a ručně ověřenou jednotku. Předpokládané, výchozí a přepsané jednotky lze povolit společnou volbou. Starší F6.1 a chybějící provenance mají samostatnou volbu. Povolené hodnoty z těchto skupin zůstávají podmíněné. Neznámý cíl fyzikálního pole, neúplná provenance a rozpor s cílem brání porovnání. Analýza nevypočítává nový převod.
- Invariantní desetinná čísla se ověřují zpětným porovnáním zápisu a porovnávají numericky. Absolutní a relativní tolerance mají výchozí hodnotu nula. Tolerance jsou alternativní meze pro označení rozdílu mimo toleranci. Přesná neshoda zůstává viditelná i pod tolerancí. Relativní rozdíl proti nule se nevyčísluje. Dlouhé relativní rozvoje jsou viditelně zkrácené na osm desetinných míst, pro posouzení tolerance se použije přesný poměr. Číselné minimum, maximum a rozpětí se počítají pro skupinu s jednou srovnatelnou hodnotou na feed.
- Cena vyžaduje stejné cenové pole, měnu, daňový i množstevní základ. Rozsahy se počítají jen uvnitř skupin stejného základu a uvádějí feed minima a maxima. V nastavení lze vybrat sémantická pole základu nebo výslovné předpoklady pro chybějící údaje. Výsledek s předpokladem je podmíněný. Volba referenčního feedu nikdy neumožní porovnat CZK s EUR jako stejnou veličinu.
- Tabulka výsledků používá globální filtr a stabilní pořadí podle klíče. Detail zobrazuje přítomnost, hodnotu vedle použitého základu a konkrétní záznamy. Každý záznam nese `GenerationIdentity` a ordinal, které přebírá stávající sémantický detail a prohlížeč XML. Schránka z F5.1 kopíruje geometrii výběru bezpečnou tabulkou a textem. Běžné stránkování a porovnání čtou pouze index.

## Relace, výkon a omezení

`FeedCatalog.Compare` používá stávající `GenerationPins` přes navigační relaci `IndexSearch`. Rozsah aktivních generací se vybírá v jedné transakci. Obnova pinů běží nezávisle na dotazu, stránkování i dialogu. Uzavření čeká na operaci i obnovu pinů a uvolní dočasnou databázi. Při vypršení relace lze spustit nové porovnání. Stavy operace se zobrazují v Analýze a běh je evidovaný ve správě úloh Shellu.

Čtení členů je dávkované po nejvýše 256 záznamech přes existující indexy SQLite. Dočasná SQLite databáze pod pracovním katalogem drží vybranou projekci a souhrn, používá stránkování pokračovacím klíčem a při běžném ukončení se uvolňuje. Porovnávání drží jednu skupinu s nejvýše jedním reprezentovatelným záznamem na feed, duplicitní záznamy zůstávají v samostatně stránkovaných členech. Katalogové schéma, indexační algoritmus a distribuce workeru zůstávají beze změny.

| Rozpočet | Mez |
| --- | --- |
| Rozsah | 32 feedů, 4 složky identity, 12 porovnávaných polí |
| Záznamy | 250 000 analyzovaných záznamů na relaci |
| Výsledky | 40 identit či záznamů na stránku v UI, nejvýše 64 v API |
| Hodnoty | 32 položek na pole a reprezentaci, 4 096 bajtů na hodnotu, 16 384 znaků součtu projekce jednoho záznamu včetně provenance |
| Dočasná databáze | 96 MiB rozpočet serializované projekce a klíčů, 192 MiB tvrdá mez databáze, 4 MiB nastavená SQLite cache |
| Čas | Až 2 minuty pro čtení záznamů, dalších 30 sekund pro souhrn, 15 sekund pro čtení stránky či detailu |

Při vyčerpání vstupního rozpočtu jsou výsledky označeny jako neúplné a lze zmenšit rozsah. Tvrdé vyčerpání disku ohlásí chybu s výzvou ke zmenšení rozsahu. Aktuální pracovní postup porovnává připnuté aktivní generace a zobrazuje dostupné kandidáty v pokrytí. Tvrdé ukončení procesu může zanechat dočasný soubor v pracovním adresáři katalogu. Cílené měření používá syntetická data, takže výsledky charakterizují ověřený vzorek a jeho rozsah.

Release Windows x64 je v `artifacts/current/RadimHub.Shell.exe` a obsahuje izolovaný XML worker s vlastním runtime. Jde o vývojové předání k review bez samostatného vydání komponent. [Cílené testy, měření a vizuální evidence](evidence/xml-feed-explorer-phase-g1/README.md)
