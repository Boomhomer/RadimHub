# G4 – obohacování dat

Implementace používá `ComparisonSession`, `ComparisonRules`, neměnné indexové
generace a existující `AnalyticalPins`/`AnalyticalStore`. Nevytváří nový katalog
ani mapovací engine. Backend nemá závislost na WinForms.

Vstup obsahuje původní sloupce a řádky. CSV/TSV parser podporuje uvozovky,
oddělovače uvnitř textu a víceřádkové hodnoty. Prázdná neuzavřená buňka je
`null`, explicitní `""` je prázdný text. Nula ani N/A nejsou automaticky prázdné.
Záhlaví a oddělovač určuje uživatel. Náhled ukazuje prvních 50 řádků.

Klíč tvoří 1 až 4 textová sémantická GUID přiřazená vstupním sloupcům.
Jedna složka identifikátoru má nejvýše 512 znaků; delší vstup je výslovně odmítnut.
Výchozí porovnání je přesné; ořez a ignorování velikosti jsou explicitní.
Počáteční nuly a vnitřní oddělovače se zachovávají. Dávková projekce čte až
64 unikátních identit jedním indexovým SQL dotazem; opakované vstupy sdílejí
vyhodnocení a zachovávají samostatné pořadí i ruční změny.

Strategie `NoConflict` vyžaduje úplnou evidenci bez konfliktu, `Agreement`
navíc shodu alespoň dvou zdrojů. `Priority` používá explicitní pořadí,
`SelectedSource` první konkrétní zdroj a `ManualOnly` nic automaticky nevybírá.
Priorita pole přebíjí globální prioritu. Rozdíly zůstávají viditelné i po
prioritním nebo ručním výběru. Nejednoznačný produkt se automaticky nevybírá.
Ruční text nemá smyšlenou zdrojovou provenanci; lze obnovit automatický výsledek.

Srovnatelnost a fyzikální důkazy pocházejí ze společných pravidel G1/G2/F6.2.
Předpokládané a historické jednotky vyžadují souhlas a nesou podmíněnost.
Ceny vyžadují měnu, daňový a množstevní základ. Nula skladu je platná.
Vícehodnotová posloupnost jednoho zdroje se zachovává; explicitní sjednocení
uchovává všechny přispívající kandidáty. Přesné duplicity se odstraňují jen
na vyžádání. URL se nepřepisují a obrázky se nestahují.

Vybraná hodnota uchovává záznam, feed, generaci, akvizici, mapovací revizi,
původní a interpretované hodnoty, jednotkové důkazy, cenový základ, úplnost,
podmíněnost, strategii a druh ručního zásahu. Stránkovaní kandidáti otevírají
existující `SearchRecordPane`; aktivace nového indexu nepřesměruje relaci.

Tabulkový výstup zachovává vstupní sloupce; pole nabízí Append, FillEmpty,
Compare a ReplaceColumn jako výstupní projekce. Zdrojová data se nemění.
Předvolby se ukládají v existující modulové konfiguraci `AnalyticsPreferences`;
neobsahují vstupy, výsledky ani přístupové údaje. UI nabízí uložení,
přejmenování, duplikaci a odstranění.

Rozpočty: 20 000 vstupů, 64 vstupních sloupců, 32 výstupních polí,
1 280 000 vstupních buněk, 32 MiB vstupních textů, 1 000 000 znaků hodnoty.
Porovnávací relace nadále omezuje indexové podklady na 250 000 záznamů a
96 MiB payloadu; G4 nemění veřejný limit 12 polí běžného porovnání.
Obohacení má vlastní limit 96 MiB projekce, analytický SQLite strop 192 MiB
a tříminutový limit výběru. Při omezení zůstávají nepřečtené vstupy
neověřitelné. Souhrn odděluje vstupní řádky, neprázdné identity a buňky.
Filtry se vyhodnocují nad celým dostupným výsledkem, nikoliv stránkou.

Nová evidence vzniká v cíleném režimu `g4` backendového testovacího programu.
Kombinovaný průchod publikovaným Shellem a společné měření G4/G5 budou popsány
v `evidence/xml-feed-explorer-phase-g4-g5/README.md`; jejich dokončení tento
dokument sám nepotvrzuje. Verze se podle výslovného zadání nezvyšují.
