# G5 – společné exportní centrum

`ExportSource` odděluje stránkovaný zdroj, stabilní schéma sloupců a proud
typovaných `ExportRecord`/`ExportValue`. `ExportProfile` určuje pořadí,
záhlaví, typy, původní reprezentaci, práci s více hodnotami, dlouhým textem,
metadaty a formátem. Backend nemá WinForms ani závislost na nainstalovaném
Excelu. Společný dialog využívá existující `ExplorerOperations` a úlohy Shellu.

## Technologie a typování

XLSX zapisuje `ZipArchive` a `XmlWriter` ze standardní knihovny .NET.
Nevzniká další produktová závislost ani požadavek instalace COM komponent.
Zápis worksheetů je proudový; sdílená tabulka všech textů se nevytváří.
Používají se skutečné `inlineStr`, `n` a `b` buňky. Datum/čas je jednoznačný
ISO text. Čísla s více než 15 významnými číslicemi se místo zaokrouhlení
ukládají jako text s diagnostikou. Identifikační sloupce nelze profilem
přetypovat na číslo. Nula a prázdná buňka se odlišují.

Základ vychází z dokumentace Microsoftu:
[typ buňky a inlineStr](https://learn.microsoft.com/en-us/dotnet/api/documentformat.openxml.spreadsheet.cell)
a [limity Excelu](https://support.microsoft.com/en-us/excel/excel-specifications-and-limits).
Podporované výstupy mají nejvýše 1 000 000 datových řádků a 256 rozvinutých
sloupců, tedy méně než formátových 1 048 576 × 16 384. Kontroluje se limit
32 767 znaků a počet konců řádků v buňce. Textové identifikátory nepoužívají
vzorce, takže nevzniká vědecký zápis ani ztráta počátečních nul.

Texty připomínající vzorec, URL i externí odkazy zůstávají prostým textem.
Nezapisují se vzorce, makra, připojení, hyperlink vztahy ani externí relace.
Doslovné sekvence `_xNNNN_` a znaky mimo XML jsou bezpečně kódované podle
SpreadsheetML; zachovává se Unicode, tabulátor, CR a LF.

## Zdroje a rozsahy

| Pracovní plocha | Dostupný rozsah |
| --- | --- |
| XML prohlížeč | Všechny dostupné záznamy vybrané cesty, aktuální stránka, struktura otevřeného dokumentu |
| Vyhledávání | Všechny dostupné shody původního dotazu v připnuté relaci, explicitní limit 10 000 shod |
| Hromadné vyhledávání | Celý dostupný seznam vstupů a jejich stavů |
| Porovnání feedů | Celý dostupný výsledek nebo globální filtr; souhrnná projekce identit a počtů |
| Duplicity | Všechny dostupné skupiny odpovídající aktuálním filtrům |
| Kvalita dat | Všechna dostupná zjištění aktuálního filtru |
| Strukturální monitoring | Všechny události aktuálního filtru |
| Historie sortimentu | Celý dostupný výsledek nebo globální filtr |
| Historie hodnot | Změny jednotlivých polí s oběma hodnotami, příčinou a rozdílem; celý dostupný výsledek nebo filtr |
| Časová historie produktu | Dostupné body i mezery vybrané historie |
| Obohacování | Celá relace, globální filtr, aktuální stránka nebo vybrané vstupní řádky |

Zdrojové adaptéry čtou stránkovaná backendová rozhraní. Export celku není
záměrně omezen na zobrazenou stránku. Neprovádí se nový dotaz nad novými
aktivními generacemi. Omezení indexu, relace, identit i hodnot zůstávají
zjistitelná přes povinný diagnostický sloupec i bez aplikace. Shody hledání
jsou výslovně označené jako shody v dostupných indexech, nikoliv celý sortiment.
Výběr libovolných řádků je nabízen pouze v G4; ostatní dialogy nabízejí jen
uvedené skutečně implementované rozsahy.

## Profily a pracovní plocha

Profily jsou součástí existující modulové konfigurace, nikoliv globálních
nastavení. Obsahují verzi formátu JSON `1`, stabilní ID sloupců/GUID polí,
vlastní záhlaví, pořadí a typy. Dialog nabízí uložení, změnu názvu, duplikaci,
odstranění, obnovení výchozího profilu a samostatný JSON import/export.
Profil s chybějícím polem lze otevřít; neplatné sloupce lze odškrtnout a
profil opravit. Nepřemapovává se automaticky podle názvu.
Při překročení 512 KiB celého nastavení pracovní plochy se zápis odmítne
s upozorněním a předchozí platná konfigurace se zachová.

Výchozí produktová projekce G4 preferuje vstupní identifikátor, EAN, název,
značku, PN a další dostupná pole společného schématu v pracovním pořadí
zadání. Chybějící sémantická pole se nevymýšlejí. Uživatel může pořadí a
záhlaví upravit pro následné ruční importy; připojení k ERP se nevytváří.

Dialog poskytuje náhled pěti řádků, výstupní cestu, zrušení i akce pro
otevření dokončeného souboru nebo jeho umístění. Pokročilé nastavení je
sbalitelné. Výchozí XLSX obsahuje záhlaví, ukotvení a automatický filtr,
přiměřené šířky, bez slučování a bez zalamování. Zalamování lze povolit.

## Více hodnot, dlouhé údaje a provenance

Pole lze spojit explicitním oddělovačem, rozvinout do číslovaných sloupců
s limitem nebo v XLSX uložit do listu Výskyty s odkazem na původní řádek,
ID pole, pořadí výskytu a pořadí části. Překročení počtu rozvinutých sloupců
je chyba, nikoliv tiché oříznutí. Dlouhý text se výchozím nastavením odmítne;
uživatel může zvolit propojený list nebo explicitní evidované zkrácení.
Tyto limity formátu jsou odlišené od neúplnosti zdrojového údaje.

Volitelný list Provenance obsahuje doložený původ včetně připnuté generace,
akvizice, mapovací revize, původní a interpretované hodnoty, jednotkových
důkazů, cenového kontextu a ručního zásahu. Explicitní sjednocení G4 zachovává
všechny přispěvatele. Ručně zadaný text nemá přidělený smyšlený zdroj.
Volitelný list Informace popisuje rozsah, čas UTC a počty. Povinný diagnostický
sloupec nepodmiňuje čitelnost běžného exportu vytvořením dalších listů.

## CSV

Výchozí český režim používá středník, UTF-8 BOM, záhlaví a desetinnou čárku
u typovaných čísel. Podporovaná je i čárka, tabulátor, UTF-8 bez BOM a
invariantní desetinná tečka. Texty se správně uvozují včetně uvozovek a LF/CR.
Bezpečný režim detekuje počáteční operátory i po whitespace, řídicích nebo
formátovacích znacích a normalizaci Unicode. Nebezpečný text se prefixuje
apostrofem; změna je výslovně uvedená v diagnostice. Skutečné záporné číslo
zůstává číselným údajem. Bezpečné uvozování se uplatní i na záhlaví a diagnostiku.

Vypnutí volby bezpečného CSV představuje strojový režim s doslovnými texty.
Pro jednoznačná čísla se současně vypíná desetinná čárka. CSV neobsahuje typy
buněk a obyčejné otevření v Excelu nemusí zachovat počáteční nuly nebo číselnou
přesnost; pro tyto záruky je určen XLSX. Import CSV/TSV rozliší prázdnou
neuvozenou buňku a explicitní prázdný text v mezích tohoto formátu.

## Bezpečný zápis a životní cyklus

Cíl se publikuje přes přesun vlastního dočasného souboru ve stejném adresáři
až po dokončení, uzavření ZIP a flush. Existující soubor vyžaduje explicitní
přepsání nebo unikátní název; závod při kolizi skončí chybou bez přepsání.
Chyba nebo zrušení zachová původní soubor a odstraní vlastní náhodně pojmenované
dočasné soubory. Nemažou se cizí soubory. Lokální a uživatelem zvolené síťové
cesty používají stejný postup; atomické vlastnosti přesunu na síti závisejí
také na cílovém souborovém systému.

Stavy jsou příprava, čtení, zápis, dokončování, dokončeno, rušení, zrušeno
a chyba. Procenta nejsou odhadována pro neznámý počet. UI drží zdrojovou
relaci po celou dobu modálního exportu a při ukončení vyčká na dokončení
rušení. G4 má navíc `WithExport`, které propojuje rušení a čekání na export
s likvidací vlastní relace a pinů. Existující obnova pinů běží nezávisle.

Rozpočty: 4 000 000 buněk, 1 000 000 znaků hodnoty, nejvýše 4096 výskytů
pole, 8 MiB textových podkladů jednoho výstupního řádku, 256 MiB výsledného
souboru, 256 MiB pomocného spoolu a pět minut operace. Proudový writer drží
jen aktuální řádek a malé IO buffery; nesestavuje celý sešit v paměti.
G4 zachovává vlastní limity analytických podkladů. Tyto datové rozpočty nejsou
tvrdým limitem celkové pracovní paměti procesu .NET; reálný nárůst měří evidence.

## Import XLSX

Import G4 používá stejný bezpečný Open XML přístup bez vykonávání aktivního
obsahu. Uživatel vybírá list a záhlaví. Povolen je pouze omezený ZIP,
XML bez DTD/resolveru a lokální worksheet vztah. Externí obsah se nestahuje,
makro package je odmítnut. Vzorec se nikdy nespouští, použije se pouze uložená
hodnota s upozorněním. Číselné buňky mají konkrétní varování o nemožnosti
obnovit ztracené nuly nebo přesnost. Nevymýšlejí se žádné číslice.

Limity importu: 32 MiB soubor, 512 položek ZIP, 128 MiB součet rozbalených
položek, 32 MiB jedné položky/XML, 1 MiB metadat sešitu, 100 000 sdílených
textů a 32 MiB jejich znakových podkladů. Sdílené texty i řádky se čtou
proudově. Dále platí řádkové, buněčné a textové limity G4.

## Ověření

Režim `g5` kontroluje skutečné ZIP/XML i CSV soubory a bezpečný zpětný import
XLSX. Režim `g45-perf` kombinuje měření G4/G5, všechny adaptéry, export více
stránek, globální filtr, výběr řádků a zrušení za běhu. Publikovaný Shell,
skutečný Excel, schránku, screenshoty a konkrétní naměřené výsledky dokládá
[společná evidence](evidence/xml-feed-explorer-phase-g4-g5/README.md).
Produktové verze se podle výslovného zadání nezvyšují; nejde o finální vydání H.
