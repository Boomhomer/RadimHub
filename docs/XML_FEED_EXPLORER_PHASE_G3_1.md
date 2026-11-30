# XML Feed Explorer – G3.1

## Strukturální pozorování a identita

Pracovní plocha Strukturální změny v Analýze navazuje na chronologii akvizic a pozorování C1. Používá uložené profily, jejich kanonické cesty a existující `SchemaDiff`. Přehled a dotazy zpracovávají katalogová metadata. Pro běžné čtení nepotřebují XML ani piny indexových generací.

Identita události je odvozena ze stabilního ID feedu, algoritmu, dvojice sousedních akvizic a profilů, typu události, původní a nové kanonické cesty a případné změny násobnosti. Přidání pozorování přepočítá vlastní příchozí přechod a nejbližšího následníka. Opakované pozorování, nové mapovací kontexty a přejmenování feedu zachovají identitu shodné události. Nový příchozí přechod po pozdním pozorování získá novou identitu a vlastní stav kontroly. Návrat ke starší struktuře po změně vytváří nový přechod. Záznamy před chronologií C1 se zobrazí pouze pro doložené uložené dvojice profilů a bez času nebo akvizice, pokud chybí.

Monitor zobrazuje přidané a odebrané elementy a atributy, změnu namespace URI a druhu uzlu, změnu pozorované násobnosti a pokrytí, změnu kandidátní záznamové cesty a možné přesunutí či přejmenování. Potvrzené přidání a odstranění zůstávají samostatně. Návrhy souvislosti vycházejí z konzervativních pravidel C1. Profily pracují s rozvinutými jmény, proto změna prefixu při zachování URI zůstává neutrální. Statistiku pokrytí a násobnosti z malého vzorku UI označí jako omezený důkaz. Změna odhadnutého typu samotného obsahu je mimo monitorovací výčet.

## Dopad na mapování

Při uložení se eviduje zjištěná závažnost a typ dopadu. Čtení detailu navíc vyhodnotí aktuálně relevantní revize. Sleduje aktivní index, politiku aktualizace, nejnovější potvrzenou revizi, nejnovější koncept a dostupné revize evidované u pozorování. Přehled dopadů ukazuje přesné revize a pole. Výpočet navazuje na kanonické selektory, podmínky a násobnost C1 a používá stejný parser pro strukturální závislosti zdrojových jednotek. Vztah může zahrnout záznamovou cestu, povinnou nebo volitelnou vazbu, klíč, násobnost, ověřitelnou jednotkovou cestu či kontejner. Změny textu deklarace jednotky jsou mimo strukturální závěr.

- **Kritická** prokazatelná ztráta záznamové cesty, povinné vazby nebo klíče potvrzené revize, případně přímý konflikt pozorované násobnosti.
- **Upozornění** známý vliv na volitelnou vazbu, násobnost nebo jednotkový kontext.
- **Informace** doložená přidaná nemapovaná cesta nebo jiná změna bez zjištěného dopadu.
- **Neurčený dopad** neúplný strukturální důkaz nebo potřebný kontext.

Výsledek aktualizace a zaznamenaná kompatibilita jsou v detailu oddělené od monitorovací klasifikace. Otevření Mapování volí přesnou dostupnou akvizici a dotčenou revizi a zaměří dostupnou vazbu. Při nedostupném historickém snapshotu může uživatel zvolit aktuální dostupný kontext. Změnu plánu a potvrzení nadále řídí stávající postup F4.1.

## Aktualizace, uložení a retence

Indexační cesta ukládá změnu při potvrzeném pozorování C1, včetně kandidáta ve stavu Review. Pokud sémantické zpracování odmítne již ověřenou akvizici kvůli mapování, aktualizace použije stávající strukturální profil nebo jednorázově provede strukturální profilování pod rozpočtem aktualizace. Původní výsledek Review i dostupná aktivní generace zůstávají v platnosti. Platné pozorování přetrvá při pozdější chybě aktualizace. Ruční profilování zaznamenává také novou akvizici se známým profilem. Při shodném profilu nevzniká rozdíl. Vadné XML se k pozorování nedostane.

Katalog přechází ze schématu 8 na schéma 9. Transakční migrace použije uložené chronologické rozdíly a profily. Indexovaná tabulka uchovává identitu přechodu, vyhledávané znaky události, závažnost a čas kontroly. Detail čte profily existující historie. Označení je vratné pro jednotlivý či vybraný výběr, celou právě zobrazenou stránku nebo přesný přechod pozorování. Hromadné akce zobrazují rozsah před potvrzením. Při odstranění feedu nebo podkladové historické evidence se odpovídající metadata odstraní cizími klíči. Odstranění samotného XML snapshotu zachová strukturální metadata a dostupnost snapshotu se zobrazí v detailu.

## Práce s monitoringem

Knihovna přidává jeden sloupec s počtem nezkontrolovaných změn a nejvyšší závažností a přechod do vybraného feedu. Přehled ukazuje počet feedů s novými změnami, nezkontrolovaných událostí a kritických změn. Oba ukazatele používají indexované katalogové agregace a existující obnovování Shellu.

Analýza zpočátku ukazuje nezkontrolované události. Filtry umožňují rozsah feedů a skupin, období, závažnost, druh, stav kontroly, dopad a část kanonické cesty. Stránka a souhrn používají stejný katalogový snapshot. Kurzor řadí podle času pozorování, pořadí akvizice a ID. Stránka je omezená na 64 položek, UI používá 40. Čtecí dotazy mají osm sekund a podporují přerušení SQLite. Výskyty jednotlivých cest vycházejí z nejvýše 256 uložených pozorování stejného feedu a algoritmu. V delší historii se první výskyt a první nepřítomnost označí jako neznámé. Nepřítomnost potvrzuje pouze úplný profil. Diagnostika v detailu a typovaná schránka zachovávají kanonickou namespace-aware cestu.

## Ověření

Cílené testy G3.1 používají syntetická data a skutečný worker pro akvizici, profilování, sémantickou kompatibilitu a aktualizaci. Pokrývají opakované, pozdní a vracející se pozorování, namespace a prefixy, elementy a atributy, jednotkový kontext, povinná a volitelná pole, klíč, záznamovou cestu, pokrytí a násobnost, stav Review a chybu po profilování, vadné XML, globální filtry, stránkování, označování, uložení stavu a migraci. Kombinovaný průchod zahrnuje G2.1 a G3.1 v publikovaném Windows x64 Shellu.

- [G2.1](XML_FEED_EXPLORER_PHASE_G2_1.md)
- [Cílené ověření a snímky](evidence/xml-feed-explorer-phase-g3-1/README.md)
