# Evidence historické analytiky G3

## Cílené ověření

| Scénář | Čerstvě ověřený rozsah |
| --- | --- |
| **g31h** | Dopad před a po změně, konzervativní klasifikace, migrace se zachováním kontroly, starší přechod, čitelné a kanonické cesty a stabilní kurzory |
| **g32** | Přidání, odebrání, zachování, duplicitní členové, počáteční nuly, složené klíče, omezené a selektivní indexy, změna selektoru a záznamové cesty, kandidát, retence, neměnný odkaz, globální filtr, rozpočet a zrušení |
| **g33** | Hodnoty a obě reprezentace, ceny včetně nuly, měny a daně, dostupnost a zásoby, množiny, normalizace, změny interpretace, mezery, návrat, oddělené feedy, minulý detail a úklid |
| **g11**, **g21** | Přímí konzumenti sdíleného analytického čtení, pravidel srovnání a důkazu fyzikálních hodnot |

Použili jsme izolované katalogy se syntetickými vstupy. Publikace Windows x64 zachovává izolovaný XML worker a jeho přiložený runtime. Vývojová etapa nepředstavuje schválené nové produktové vydání. Verze Shellu a modulů proto zůstaly stejné.

## Kombinovaný průchod publikovaným Shellem

Průchod ověřil čitelnou cestu, dopad před a po změně a samostatný počet starších strukturálních přechodů. Historie sortimentu ukázala výběr konkrétních generací, přidanou, odebranou a zachovanou identitu, duplicitní členy, pokrytí a detail původního záznamu. Historie hodnot ověřila cenový a skladový rozdíl, opravu interpretace, podmíněnost, časovou mezeru, graf, zrušení, převzetí přesného GTIN z produktového detailu a uvolnění všech pinů při ukončení modulu.

Windows při průchodu odmítl zápis do systémové schránky. Průchod ověřil pravdivé hlášení v UI a skutečný výstup serializace F5.1 z vybraných buněk. Skladové množství mělo číselný typ a předpokládaná cena nesla značku podmíněnosti. Přenos do systémové schránky zůstává v tomto běhu neověřený.

| Snímek | Motiv | Obsah |
| --- | --- | --- |
| [01 Čitelná strukturální cesta](screenshots/01-strukturalni-cesta.png) | Světlý | Namespace, původní a nová cesta, samostatné souhrny |
| [02 Výběr generací](screenshots/02-vyber-generaci.png) | Světlý | Skutečné akvizice, stavy a revize, dvě přesně zvolené generace |
| [03 Souhrn sortimentu](screenshots/03-sortiment.png) | Světlý | Doložené směry změn, fyzické záznamy, identity a graf |
| [04 Odebraná identita](screenshots/04-odebrana-identita.png) | Světlý | Globálně filtrovaný výsledek a konkrétní historický člen |
| [05 Změny hodnot](screenshots/05-zmeny-hodnot.png) | Světlý | Historická cena a změna nulového skladového množství |
| [06 Stejná akvizice](screenshots/06-stejna-akvizice.png) | Světlý | Oprava mapování, původní hodnoty, obě revize a provenience |
| [07 Cenová řada](screenshots/07-cenova-rada.png) | Světlý | Čas akvizice, mezera bez indexu, podmíněný cenový základ |
| [08 Skladová řada](screenshots/08-skladova-rada-tmavy-motiv.png) | Tmavý | Kompatibilní číselná řada, doložená nula a mezera |

Snímky vznikly ze skutečně vykreslených oken při nativních **96 DPI**. Zdrojem publikace je commit `35d4399fc29ab5bb7038cebacb70f6e6e35f2a30`. Syntetické akvizice v průchodu mají nastavené datum a rozestupy pro ověření osy času. Rozložení ve vyšším nativním DPI patří do kvalifikace etapy H.

Průchod spouští `HistoryJourney` z projektu `tests/RadimHub.XmlFeedExplorer.F2` prostřednictvím `DOTNET_STARTUP_HOOKS` a proměnné `RADIMHUB_G3_HISTORY_EVIDENCE`. Používá izolovaný katalog v adresáři evidence a ukládá výsledek včetně DPI do `result.json`.

## Měření

Jediný běh **g3-history-perf** proběhl nad čtyřmi připravenými generacemi po 1 200 záznamech a třech sledovaných polích. Párová analýza 2 400 záznamů trvala 610,54 ms, první stránka 5,35 ms, další stránka 2,52 ms a čtyřbodová historie jednoho produktu 178,00 ms. Nárůst naměřené pracovní sady byl 8 843 264 bajtů. Dočasná databáze měla 3 432 448 bajtů. Skutečné přerušení SQLite ve fázi sestavování skupin včetně úklidu trvalo 250,54 ms.

## Převzatá evidence a hranice

Převzali jsme platnou evidenci akvizice a validace B/B1, chronologie C/C1, indexačních těl D/D1, aktualizací a retence E/E1, mapování F4/F4.1, schránky F5.1, normalizace F6.2, analytiky G1/G1.1 a kvality G2/G2.1. Opravy monitoru navazují na předchozí kombinovaný průchod G2.1 a G3.1. Úplné regrese, všechny starší průchody, velké benchmarky, kvalifikace všech variant schránky a jednotek, ostatní moduly a skutečné dodavatelské feedy zůstaly mimo cílený rozsah.

- [G3.1 Hardening](../../XML_FEED_EXPLORER_PHASE_G3_1_HARDENING.md)
- [G3.2 Historické změny sortimentu](../../XML_FEED_EXPLORER_PHASE_G3_2.md)
- [G3.3 Historie hodnot, rozpočty a měření](../../XML_FEED_EXPLORER_PHASE_G3_3.md)
- [Předchozí evidence G2.1 a G3.1](../xml-feed-explorer-phase-g3-1/README.md)
