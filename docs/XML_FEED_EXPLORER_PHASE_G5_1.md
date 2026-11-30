# G5.1 – provenience, náhled a historická evidence

G5-01 zachovává požadovanou provenanci v obou formátech. XLSX používá
dosavadní pomocný list. CSV přidává před diagnostiku sloupec
`Provenance (JSON)`. Každý řádek obsahuje objekt, jehož klíče jsou stabilní
identifikátory vybraných zdrojových sloupců. Hodnoty jsou zdrojové popisy
provenance včetně původních JSON řetězců. Prázdná buňka znamená, že daný
řádek nemá žádný dostupný popis provenance. CSV i jeho evidence se
publikují společně jako jediný soubor. Pomocné soubory se otevírají jen
pro XLSX a jen pro skutečně zvolené pomocné listy.

CSV s volbou listu Informace, listu Výskyty nebo se způsobem zpracování
dlouhých buněk určeným pro XLSX se odmítne před otevřením zdroje i výstupu.
Dialog vysvětluje omezení. Dříve uložený profil lze otevřít a opravit
v editoru, který nastavení při importu zachová. Samostatná validace blokuje
náhled, uložení a zápis nekompatibilní kombinace. Ukotvení, filtr a zalamování
jsou pouze vzhledové volby XLSX.

G5-02 používá `ExportProjection` pro náhled i zápis. Společná projekce
rozvine sloupce, vybere původní nebo interpretované údaje, aplikuje
oddělovače, nastaví výsledný typ buňky, chrání CSV text a doplňuje diagnostiku.
Přesná čísla mimo podporovanou přesnost jsou text. Platná záporná čísla
zůstávají číselná. XLSX writer převádí zvolený logický typ do odpovídajícího
elementu a CSV writer pouze uvozuje připravený text. Pomocné hodnoty se
promítají jako odkazy na listy a writer je ukládá proudově.

Náhled vyhodnotí nejvýše pět řádků bez vytváření exportních souborů.
Rozvinuté názvy, hodnoty, diagnostika a případný sloupec provenience
odpovídají zvolenému profilu. Uživatel vidí upozornění, že další řádky
mohou překročit limity formátu. Datové a úložné rozpočty platí i nadále.

G5-03 přenáší diagnostiku obou stran historických změn a každé hodnoty
časové řady mimo volitelnou provenanci. Pokrytí sémantického pole je
samostatný údaj. Diagnostika hodnot sleduje pokrytí zvolené reprezentace
včetně doložené prázdné a chybějící hodnoty, zkrácení, vynechaných výskytů
a neznámé úplnosti. Stav srovnání, cenový základ, původ jednotky,
nedostupný jednotkový důkaz a podmíněnost se přidávají podle dostupných dat.
Řádek změny přenáší stav a příčinu i v případě vynechání samostatných
sloupců stavu a příčiny. Nulová hodnota zůstává doloženou hodnotou.

Časová řada rozlišuje potvrzenou nepřítomnost, chybějící index, odstraněnou
generaci, neověřitelný bod, nejednoznačnou identitu a nekompatibilní mapování.
V exportu označeném „pouze změny“ se po výběru skupin znovu použije filtr
na jednotlivé hodnoty. Totéž platí pro filtr nejistých hodnot.

Cílený test zapisuje CSV a XLSX nad stejnými daty jako náhled a porovnává
výsledné buňky a záhlaví. Kontroluje také fyzické XLSX typy, obě provenance,
chybové profily bez otevření souboru a skutečný historický export při
rozdílném cenovém kontextu a zkrácené hodnotě. Výsledky jsou ve
[společné evidenci](evidence/xml-feed-explorer-phase-g4-1-g5-1/README.md).
