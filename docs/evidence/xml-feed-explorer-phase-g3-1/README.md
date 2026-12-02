# Evidence G2.1 a G3.1

## Nově ověřené scénáře

Cílené scénáře `g21`, `g11` a `g31` prošly nad izolovanými syntetickými daty. `g21` ověřil čtyři nálezy kontroly kvality. `g11` ověřil bezprostřední dopad změny společné logiky jednotek a čtení indexovaných hodnot. `g31` ověřil projekci událostí, typy strukturálních změn, dopad na mapování, opakování a pozdní příchod pozorování, stav Review, chybu po platném profilování, odmítnutí vadného XML, skupinové a časové filtry, stabilní kurzor, počty, trvalý vratný stav a migraci 8 → 9. Scénář shodného obsahu použil ekvivalentní lokální výsledek aktualizace Beze změny.

Kombinovaný průchod běžel z publikovaného Windows x64 Shellu s izolovaným workerem a jeho runtime. V G2.1 vyzkoušel podmíněný nález historické hodnoty, odmítnutí číselného pravidla nad textem, úplnost výsledkového výřezu, přesný počet dostupných nálezů a kopírování označeného důkazu. V G3.1 spustil změnu syntetického feedu s potvrzeným mapováním. Ověřil přidanou cestu, odstraněnou povinnou cestu, stav Review se zachovanou aktivní generací, indikátory v Knihovně a Přehledu, globální filtr, detail revize a vazby, otevření přesné akvizice v Mapování, kontrolu události, snížení počtu nezkontrolovaných změn a zachování stavu po opětovném spuštění modulu.

## Vizuální evidence

Všech sedm snímků zachycuje skutečný publikovaný Shell. Okno hlásilo **96 DPI** při každém snímku. Zdrojový commit sestavení je `79cdbf68d8cfed876f5a82e96d39935013e14f20`.

| Snímek | Motiv | Zachycuje |
| --- | --- | --- |
| [01 Kvalita dat](screenshots/01-kvalita-dat.png) | Světlý | Podmíněná historická hodnota, zkrácený důkaz a dostupné nálezy |
| [02 Knihovna](screenshots/02-knihovna.png) | Světlý | Stav Review a počet nových strukturálních změn |
| [03 Přehled](screenshots/03-prehled.png) | Světlý | Agregace feedů, nezkontrolovaných událostí a kritických změn |
| [04 Monitoring](screenshots/04-monitoring.png) | Světlý | Události vybraného feedu, možné přejmenování a doložené přidání a odstranění |
| [05 Dopad na mapování](screenshots/05-dopad-na-mapovani.png) | Světlý | Kritická ztráta ceny a dotčená revize |
| [06 Zkontrolováno](screenshots/06-zkontrolovano.png) | Světlý | Revize a kontrolovaný záznam ve filtrované historii |
| [07 Tmavý motiv](screenshots/07-tmavy-motiv.png) | Tmavý | Zbývající nezkontrolované změny a výskyty cest po novém spuštění modulu |

## Převzatá evidence a hranice

Převzatá evidence pokrývá nezměněné chování akvizice a validace B1, chronologii a kompatibilitu C1, řízení aktualizací a obnovu E a E1, mapovací editor F4/F4.1, schránku F5.1, normalizaci F6.2 a stávající analytické pracovní plochy G1 a G2. Úplné regrese, celá kvalifikace schránky či jednotek, velké XML benchmarky, skutečné dodavatelské feedy a další moduly byly mimo cílený průchod. Vyšší nativní DPI zůstává kvalifikačním požadavkem etapy H.

Počty a priority monitoru platí pro doložená pozorování. Historie konkrétní cesty má omezené okno a profil může mít nedostupný XML snapshot. Mapovací role v detailu vycházejí z aktuálně dostupných revizí. Klasifikace uložené události je samostatná od schvalování aktualizace a od provedené kompatibilitní kontroly.

- [Opravy G2.1](../../XML_FEED_EXPLORER_PHASE_G2_1.md)
- [Strukturální monitoring G3.1](../../XML_FEED_EXPLORER_PHASE_G3_1.md)
