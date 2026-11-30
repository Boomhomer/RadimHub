# XML Feed Explorer – G2

## Pracovní plochy

Sekce Analýza obsahuje Porovnání feedů, Duplicity a Kvalitu dat. Používá sdílené záložky, ovládací prvky, pracovní tabulky a motivy XML Feed Exploreru. Každý běh pracuje se zvoleným feedem, výběrem jednotlivých feedů a skupin nebo se všemi feedy. Výsledky patří ke konkrétním připnutým generacím. Uložení nového zadání uvolní předchozí výsledky. Podrobný záznam používá detail z Vyhledávání a stávající navigaci do XML prohlížeče.

Duplicity rozlišují kolize uvnitř feedu a stejný klíč napříč feedy. Druhý případ je informativní. Klíč používá jedno až čtyři textová sémantická pole ve zvoleném pořadí. Z původních hodnot zachovává nuly i délku a velikost písmen a ořez mezer mění pouze podle zadání. Opakování téhož identifikátoru v záznamu, několik odlišných hodnot, chybějící identita, omezená množina a nepokrytý klíč mají vlastní diagnostiku. Počet ve skupině odpovídá dostupným záznamům. Detail uchovává všechny známé členy a stránkuje je.

Filtry působí nad uloženou částí výsledku, včetně feedu, pravidla, pole, produktové identity, závažnosti, jistoty a typu duplicit. Stránka používá stabilní kurzor. Nález zachovává kód podmínky a diagnostiky, pole, původní a interpretované hodnoty v dostupném omezeném výřezu a přesnou identitu generace a ordinal. To umožňuje otevřít i záznam bez klíče. Nález jedinečnosti odkazuje také na skupinu kolize. Kopírování buněk používá typovanou schránku F5.1. Identifikátory jsou text, bezpečná číselná pole zůstávají čísly a textová varianta chrání před výrazy tabulkového procesoru.

## Pravidla

| Oblast | Výchozí pravidla |
| --- | --- |
| Identifikace | GTIN-8/12/13/14, ASCII číslice, kontrolní číslice, opakování, mezery a přítomnost. Volitelný formát PN/MPN. |
| Základní informace | Neprázdný název a značka. |
| Logistika | Přítomnost a kladnost osmi netto a brutto polí, vztah hmotnosti brutto a netto, upozornění na menší odpovídající rozměr balení. Rovnost hmotností lze zapnout. |
| Ceny | Přítomná nezáporná nákupní cena a formát měny. Volitelná prodejní cena, DMOC a vztahy mezi cenami. |
| Klasifikace | Formální KN8 a alpha-2, volitelný verzovaný seznam zemí a vlastní seznam energetických tříd. |
| Obrázky | Přítomnost a syntaxe hlavního obrázku a galerie, opakované adresy v galerii. |

Editor podporuje povinnou a neprázdnou hodnotu, délku, seznam povolených a zakázaných hodnot, číselný rozsah a znaménko, omezení celých čísel a desetinných míst, formáty, vztah dvou polí se šesti operátory, jedinečnost a galerii. Každé pravidlo má stabilní ID, aktivitu, závažnost, reprezentaci, parametry a volbu, zda zobrazovat jednotlivé nevyhodnotitelné kontroly. Jedinečnost navazuje na pravidla identity a používá původní text. Správce umožňuje vytvoření, úpravu, duplikaci, aktivaci, deaktivaci, odstranění vlastního pravidla a obnovení výchozích pravidel. Odkazy zůstávají vázané na GUID polí. Chybějící pole vyžaduje opravu či deaktivaci.

Rozsah a dokument pravidel se ukládají do existujícího versionovaného nastavení pracovní plochy. Dokument pravidel má schéma 1, limit 128 KiB a maximálně 128 uložených pravidel. Deserializace odmítá neznámé vlastnosti a typy pravidel. Aplikační hodnoty, skupiny výsledků ani piny se do preferencí neukládají.

## Jistota, pokrytí a souhrny

Závažnost pravidla je chyba, upozornění nebo informace. Jistota se eviduje zvlášť jako doložená, podmíněná nebo nevyhodnotitelná. Semantické pokrytí vychází z revize a výběru polí připnutého indexu. Rozlišuje nenamapované, neindexované, významově nekompatibilní a dostupné pole. Kontrola zpřístupňuje také chybějící hodnotu, prázdný text, mezery a omezené hodnoty nebo množiny. Pokrytí počítá uskutečněná vyhodnocení. U feedu bez záznamové generace lze doložit chybějící pokrytí, jeho neznámý počet produktů se do jmenovatele nezapočítá.

Souhrn uvádí počet feedů a záznamů, pravidel, vyhodnocených a nevyhodnotitelných kontrol, nálezy podle závažnosti, podmíněné nálezy, počet zasažených záznamů a skupiny duplicit. Jedna kontrola může mít jeden výsledek a jeden záznam více nálezů. Zasažené záznamy se počítají pouze jednou z věcných nálezů a kolizí uvnitř feedu. Rozpad podle feedu, pravidla, pole, závažnosti a pokrytí používá počet vyhodnocených kontrol jako základ počtu vyhovujících kontrol. Pravidlo vztahu přispívá do rozpadu každého svého pole. Nedokončené čtení se odlišuje od omezení sestavení skupin. V dostupném prefixu lze prokázat existující kolizi, úplnost ani jedinečnost z takového prefixu neplyne.

Číselné kontroly používají přesné parsování desetinných hodnot z G1. Fyzikální hodnoty ověřují jednotkový cíl, význam, verzi a zdroj převodu. Odpovídající hodnoty s historickou, ručně předpokládanou, výchozí či přepsanou jednotkou lze explicitně zahrnout podmíněně. Neznámá či nekompatibilní jednotka zůstává nevyhodnotitelná. Podezřelé rozměry balení vyžadují prověření orientace. Vztah cen vyžaduje stejnou měnu, daňový i množstevní základ. Použitý předpoklad znamená podmíněný výsledek. Výchozí obchodní vztahy jsou volitelné a mají závažnost upozornění.

Kontrola KN8 a země původu ověřuje tvar a případný místní seznam. Pravidla pro obrázky používají stávající syntaktickou a bezpečnostní politiku URL. Síťová dostupnost obrázků, správnost celního zařazení a skutečný původ zboží vyžadují jiné ověření.

## Integrace a rozpočty

FeedCatalog.CheckQuality otevírá QualitySession nad stávajícím IndexSearch a sdílí s G1 načítání dávky hodnot, výpočet pokrytí, vyhodnocení identity a číselné provenience, piny AnalyticalPins a vlastněné dočasné úložiště AnalyticalStore. Definice, validace, evaluátor, souhrn a stránkovaný výsledkový model jsou v backendu XmlFeeds bez závislosti na WinForms. Aktivity v Shellu používají existující ExplorerOperations. SQLite seskupuje indexované klíče, přičemž každý záznam přispívá nejvýše jedním klíčem na pravidlo. Práce nad indexy a výsledky běží mimo UI vlákno.

| Rozpočet | Hodnota |
| --- | --- |
| Rozsah | 32 feedů, 250 000 záznamů, 32 aktivních pravidel |
| Čtení | Dávka 256 záznamů, 32 výskytů na reprezentaci pole, 4 KiB na text, sdílená mez 16 384 znaků textu a provenience na záznam |
| Dočasná data | 96 MiB evidovaného zápisu, strop databáze 192 MiB, 60 000 uložených nálezů |
| Pracovní paměť | SQLite cache 4 MiB, vyhodnocení po záznamech, nejvýše 32 pravidel na záznam a stránkované výsledky |
| Čas | Dvě minuty na čtení a vyhodnocení, 30 sekund na sestavení skupin, nejvýše 15 sekund na dotaz stránky |
| Výsledková stránka | Nejvýše 64 položek, UI používá 40 |
| Piny | Tříminutový pronájem a samostatná obnova po 25 sekundách |

Kontrola pracuje s indexovanými hodnotami. Ukončení relace zruší dotazy, vyčká na jejich doběhnutí a uvolní piny i vlastněné dočasné soubory. Přesnost je omezená rozsahem indexu, rozpočtem a případným stářím připnuté generace. Rozlišení skutečných rozpočtových mezí a pokrytí feedu a nová evidence jsou v [záznamu G2](evidence/xml-feed-explorer-phase-g2/README.md). Čtyři samostatné opravy analytického základu popisuje [G1.1](XML_FEED_EXPLORER_PHASE_G1_1.md).

Cílené scénáře G1.1 i G2 prošly. Syntetické měření 6 000 záznamů a deseti pravidel skončilo za 1,527 s. První stránka 40 nálezů se načetla za 13,6 ms. Kombinovaný průchod z Release Windows x64 ověřil reálné chování v obou motivech při 96 DPI.
