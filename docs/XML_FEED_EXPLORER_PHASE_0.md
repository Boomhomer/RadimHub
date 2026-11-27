# XML Feed Explorer – výsledek fáze 0

Výchozí main b62bc471006ef17f46ab4c35b8fae43751debf2c se proti požadovanému babe08434c6551a150984d246b2cd91c5b8707db lišil pouze doplněním pravidel testování do AGENTS.md. Práce proběhla ve stávajícím repozitáři na větvi feature/xml-feed-explorer-foundation. Výstupem je samostatný konzolový experiment a návrh pro API 1. Produkční knihovny ani registrace modulu nejsou součástí experimentu.

## Technologické rozhodnutí

Pro A použít System.Xml.XmlReader s omezením zdrojů a s nezávislým proudem XML událostí. Pro D připravit selektivní index nad Microsoft.Data.Sqlite s B-tree pro identifikátory uchovávané jako TEXT a FTS5 pro textová pole. Ověřená nativní knihovna zvládá i trigramové dotazy. Režim trigram zapínat až podle požadavků na podřetězce a po změření ceny v bajtech na hodnotu. Zápisy seskupovat do transakcí. WAL odděluje čtenáře od jednoho zapisovatele, transakční přepnutí váže dotaz na stabilní generaci. Výsledek musí nést identitu snapshotu po celou dobu navigace.

## Naměřené výsledky

| XML | Záznamy | Náhled ms | Čtení s | MB/s | Profil s | Index s | RAM navíc MB | Přesné ms | FTS ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 KB | 4 | 200,0 | 0,264 | 0,00 | 0,025 | 0,366 | 9,6 | 32,34 | 169,51 |
| 1 MB | 120 | 98,4 | 0,155 | 6,47 | 0,066 | 0,506 | 12,4 | 3,01 | 0,65 |
| 10 MB | 1204 | 101,9 | 1,229 | 8,14 | 0,466 | 0,878 | 19,9 | 2,13 | 0,44 |
| 50 MB | 6021 | 55,3 | 1,408 | 35,52 | 0,683 | 1,731 | 21,4 | 2,24 | 0,49 |
| 100 MB | 12042 | 53,5 | 3,561 | 28,08 | 3,581 | 3,822 | 23,9 | 2,60 | 0,53 |
| 600 MB | 72254 | 47,7 | 76,737 | 7,82 | 160,752 | 101,148 | 15,1 | 28,00 | 38,76 |
| 1000 MB | 120423 | 2903,7 | 227,049 | 4,40 | 127,987 | 9,521 | 14,5 | 0,99 | 0,17 |

SQLite 3.53.3. Zápis 500 dvojic příkazů jednotlivě trval 52,4 s, v dávce 322,9 ms. Zrušení rozpracované indexace včetně rollbacku trvalo 817,7 ms.

V této sérii byly všechny předběžné cíle splněny. První záznam u 50 MB byl k dispozici za 55,3 ms (cíl 2 s), u 600 MB za 47,7 ms (cíl 3 s). Dodatečná rezidentní paměť u 600 MB dosáhla 15,1 MB při cíli 256 MB. Nejpomalejší přesný dotaz trval 32,34 ms při cíli 500 ms. Zrušení se vešlo do 1 s s rezervou přibližně 182 ms.

U 600 MB zabral selektivní index po commitu včetně WAL/SHM 17,94 MB, u 1 GB 28,71 MB. Největší vstup měl náhled až za 2,90 s. Sestavení indexu trvalo u 1 GB výrazně kratší dobu než u 600 MB. Jednorázové běhy probíhaly za proměnlivé zátěže a s OS cache; příčinu rozptylu nelze z těchto dat izolovat. Před stanovením produkční garance zopakovat měření odděleně na klidném stroji s více hustotami a velikostmi záznamů.

Časy průchodů zahrnují hash. Náhled je první hotová datová projekce, přesné hledání a FTS pracují nad selektivním indexem. Srovnání s návrhovými cíli a velikost DB nelze extrapolovat na feed s mnoha krátkými záznamy, plnou indexaci nebo pomalé stahování. [Úplná metodika a reprodukce](evidence/xml-feed-explorer-phase-0/README.md) · [Naměřená data včetně hashů a diskových velikostí](evidence/xml-feed-explorer-phase-0/results.jsonl)

## Co kontrolní běh ověřuje

| Oblast | Kontrola |
|---|---|
| XML | UTF-8 syntetické dokumenty a UTF-16 s BOM, namespace a atributy, CDATA a smíšený obsah, text dlouhý čtyři miliony znaků po částech, shoda SHA-256 s nezávislým výpočtem |
| Limity | odmítnutí DTD s externí i interní entitou, hlubokého stromu a nadlimitní mapované hodnoty |
| Mapování | relativní atribut, podmíněný výběr, opakované hodnoty a last() v omezeném podstromu, odmítnutí nadlimitního fallbacku, zachování úvodních nul |
| Navigace | streamovaný návrat k pořadí 1000 ve stabilním 10MB vstupu, ověřen správný zdrojový kód |
| SQLite | přesná shoda, token, prefix, instr i FTS5 trigram; čtení během zápisu a stabilita otevřené čtecí transakce přes commit |
| Obnova | rollback při zrušení indexace, necommitnutá aktivace po pádu podprocesu a chyba SQLITE_FULL při aktualizaci; ověřen původní aktivní ukazatel a integrita při opětovném otevření |
| Distribuce | přímé spuštění win-x64 apphostu pod nezvýšeným účtem; běžící proces načetl coreclr.dll a e_sqlite3.dll přímo z publikačního adresáře |

## Rozhodnutí pro review

A lze po nezávislém review zahájit. Nejdříve ověřit rozpočet u jednotlivých obřích XML tokenů, zejména atributů, komentářů a CDATA, a vybrat hranici případné procesní izolace. Další otevřená otázka je požadovaná latence náhodné navigace blízko konce velkého snapshotu. Sekvenční návrat je korektní, ale jeho čas roste s pozicí. D/E musí změřit cenu plného indexu, velikost dávek, checkpointy, retenci a chování po skutečných I/O chybách. Politika důvěry pro automatický přístup k HTTP/UNC a přenos konfigurace mezi uživatelskými účty patří do B. Čisté distribuční prostředí bez SDK a vizuální kvalifikace patří do F/H.

Rozsah cílených testů odpovídá samostatnému experimentu. Testy a build produkční aplikace nebyly součástí této etapy. Sonda nemá UI pro vizuální kontrolu. Změny se nedotkly produkčních zdrojů, kontraktů, schémat, balení Image Converteru ani verzí vydaných komponent. Nové vydání aplikace není potřeba. [Implementační plán](XML_FEED_EXPLORER_PLAN.md) · [Engine a mapování](XML_PROCESSING_ARCHITECTURE.md) · [Schéma a úložiště](XML_FEED_STORAGE.md)
