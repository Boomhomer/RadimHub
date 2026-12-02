# Vizuální a technická evidence G1.1 a G2

## Kombinovaný průchod

Publikovaný Windows x64 Release Shell s izolovaným XML workerem používal dočasný katalog se syntetickými XML. Explicitní výběr feedů kombinoval skupinu a samostatné feedy. Tři feedy měly záznamové indexy, čtvrtý doložil chybějící pokrytí. Průchod ověřil symetrickou toleranci 20 % bez reference, zachování individuální provenience, označení podmíněného porovnání a vyřazení neúplných výsledků z filtru potvrzené shody.

Průchod také ověřil kolize uvnitř feedu a shody napříč feedy, členy skupiny, vedoucí nuly ve schránce, nastavení aktivních pravidel a vytvoření vlastního pravidla. V nálezech ověřil kontrolní číslici GTIN, chybějící či prázdný text, kladnost výšky a nevyhodnotitelnou předpokládanou jednotku. Globální filtr přepnul jistotu nálezů. Detail otevřel konkrétní záznam s chybným GTIN. Schránka předala text připomínající tabulkový vzorec jako bezpečnou textovou hodnotu. Ověřeno bylo zrušení spuštěné akce, zapsání konfigurace a uvolnění aktivních pinů a dočasných souborů při ukončení modulu. Samostatný backendový scénář načetl konfiguraci znovu, ověřil zrušení uvnitř SQLite a navigaci do zachované generace po aktivaci novější.

Všechny snímky vznikly zachycením skutečného okna. Windows Forms na každém okně zaznamenal 96 DPI. Sestavení Shellu identifikovalo zdrojový commit `58530022ab8b9bc508f2ef399a77042a71c26aac`.

| Snímek | Motiv | Obsah |
| --- | --- | --- |
| [01 – Porovnání](screenshots/01-porovnani.png) | Světlý | Skupinová tolerance a podmíněnost |
| [02 – Duplicity](screenshots/02-duplicity.png) | Světlý | Kolize klíče uvnitř feedu |
| [03 – Členové skupiny](screenshots/03-clenove-skupiny.png) | Světlý | Dva konkrétní záznamy jedné skupiny |
| [04 – Editor pravidla](screenshots/04-editor-pravidla.png) | Světlý | Vlastní pravidlo pro neprázdný název |
| [05 – Souhrn kvality](screenshots/05-souhrn-kvality.png) | Světlý | Vyhodnocení a nálezy podle feedu |
| [06 – Nálezy](screenshots/06-nalezy.png) | Světlý | Globální filtr a původní hodnoty |
| [07 – Pokrytí](screenshots/07-pokryti-tmavy-motiv.png) | Tmavý | Dokončené generace a feed bez indexu |

## Backend a výkon

Cílené scénáře G1.1 ověřují podmíněnost a provenienci porovnání, absolutní a symetrickou relativní toleranci, zvlášť úplnost vstupů a výsledků, zrušení SQLite a ochranu řízeného dočasného úložiště. Cílené scénáře G2 pokrývají identitu a všechny členy, neúplnost, GTIN, logistiku, cenové základy, text, KN8, formát země a syntaxi URL, konfiguraci, agregace, globální stránkování, změnu generace a životní cyklus.

Výkon byl měřen pouze za běhu analytické kontroly nad připravenými indexy. Menší syntetická sada 3 × 2 000 produktů měla deset aktivních pravidel, celkem 60 000 pokusů o kontrolu a 2 000 skupin shod napříč feedy. Tento rozsah umožnil zachytit průběh při několika desítkách dávek bez nové kvalifikace akvizice nebo indexace.

| Metrika | Hodnota |
| --- | --- |
| Feedy a záznamy | 3 / 3 prohledané feedy, 6 000 záznamů |
| Pravidla a pokrytí | 10 aktivních pravidel, 54 000 vyhodnocených a 6 000 nevyhodnotitelných kontrol |
| Výsledky | 5 400 upozornění, 5 400 dotčených záznamů, 2 000 skupin shod napříč feedy |
| Doba kontroly | 1,527 s |
| První stránka nálezů | 13,6 ms, 40 řádků |
| Nárůst pracovního setu | 9,33 MiB, pozorované maximum 90,81 MiB |
| Dočasná databáze | 1 159 168 B, přibližně 1,11 MiB |
| Zrušení v SQLite a úklid | 154 ms |

Souhrn naměřeného běhu popisuje konkrétní syntetický scénář. Měření paměti používá rozdíl pozorovaného pracovního setu testovacího procesu při analytické operaci. Čas zrušení měří interval od požadavku v progress handleru SQLite do návratu volajícímu po úklidu.

## Převzatá evidence

Pro nezměněné části platí dřívější evidence připínání a vyhledávacího detailu F5/F5.1, provenience jednotek F6.2, standardu obou motivů F6 a základní analytické relace G1. Nové výsledky jsou uvedené výše. Vyšší nativní DPI čeká na etapu H. Úplná backendová regrese, úplná kvalifikace G1 a jednotek, další moduly, velké XML benchmarky, inventura skutečných feedů a opakování starších UI průchodů zůstaly mimo cílené ověření.

- [Opravy G1.1](../../XML_FEED_EXPLORER_PHASE_G1_1.md)
- [Implementace a rozpočty G2](../../XML_FEED_EXPLORER_PHASE_G2.md)
