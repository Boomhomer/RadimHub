# XML Feed Explorer F6 · Ergonomie a přístupnost

F6 vychází z revize `be56820a80cb8d131add24385e236ac4eca6b9c3`. Úpravy využívají jantarovou identitu, původní artwork, sdílený sidebar a komponenty RadimHubu.

## Pracovní plochy

| Sekce | Změny |
| --- | --- |
| Přehled | Souhrny se při užším okně skládají do dvou sloupců. Stavy zůstávají čitelné i bez barevného rozlišení. |
| Knihovna | Nastavitelné sloupce a zachovaný filtr skupiny. Aktualizace, akvizice se snapshoty a generace mají vlastní stránkování historie. |
| Prohlížeč XML | Nastavitelná stránka o 5, 10, 15, 20 nebo 25 záznamech. Strom lze skrýt. Struktura a detail mají čitelný výběr a zkratky pro kopírování. Statistiky používají tabulku nad existujícími údaji. |
| Mapování | Nastavitelný poměr zdroje, vazeb a náhledu. Zdroj a náhled lze skrýt samostatně. Dlouhé selektory jsou dostupné v tooltipu. Náhled, DnD a potvrzení revize používají dosavadní validační pravidla. |
| Vyhledávání | Nastavitelný prostor výsledků a detailu, zapamatované sloupce, ovládání rozsahu a trvale viditelný rozsah řazení. |
| Analýza | Kontrola motivu a rozložení připravené sekce. |
| Úlohy | Nastavitelný poměr fronty a výsledků. Po přijetí požadavku se čekající dokončení zrušení zobrazí textem. Průběh bez známého celku používá indikátor bez procent. |

Výběr ve stromech a běžných seznamech používá barvy plochy s jantarovým zvýrazněním a viditelným fokusem. Tabulky a kontextové nabídky používají společnou paletu. Název XML Feed Exploreru může v původní šířce sidebaru využít dva řádky. Nativní posuvníky, části `CheckedListBox`, šipky číselných vstupů a systémové dialogy přebírají vykreslování Windows. [Podpora vykreslování ovládacích prvků WinForms](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/controls/controls-with-built-in-owner-drawing-support)

## Hromadné hledání a detail

Po vyhledání se víceřádkový vstup sbalí. Počet a pokrytí jsou dostupné i při sbalení. Dělicí příčka určuje poměr seznamu identifikátorů a shod. Režim **Jen shody** dočasně skryje seznam i detail a návrat obnoví jejich rozložení. Menší okno používá souhrn podmínek a ponechá prostor oběma tabulkám. Detail lze otevřít v panelu nebo samostatném okně. **Zobrazit vstup** nebo Ctrl+F vrátí původní vstup včetně pořadí, duplicit a nul. Ctrl+C a kontextová nabídka seznamu používají typovanou schránku F5.1.

Detail zobrazuje skupinu, pole, původní hodnotu, interpretovanou hodnotu, dostupnou jednotku a stav. Hodnoty se párují pouze u úplného výřezu pole a historické vazby, která zachovává vztah jedna ku jedné. Transformace, volba první či poslední hodnoty, sloučení a hraniční stránky zobrazují množiny zvlášť. Stav rozlišuje chybějící, neindexované, vynechané a neověřené hodnoty. Celou dostupnou hodnotu lze otevřít i kopírovat z příslušné buňky.

## Nastavení a úložiště

Modul ukládá schéma 2 do stávajícího `workspace.json`. Dělicí příčky ukládají relativní poměr. Sloupce používají stabilní klíč, pořadí a logickou šířku. Běžně spravované tabulky mají i výběr volitelných sloupců. Zápis je atomický, změny se slučují a odložený zápis se dokončí při ukončení. Schéma 1 se načte s migrací dosavadního nastavení. Poškozená a novější schémata otevřou bezpečné výchozí rozložení a původní soubor zůstane k dispozici. **Výchozí rozložení** obnoví panely, sloupce a velikost stránky. Hledané hodnoty a výsledky se neukládají.

Historie používá omezené dotazy s kurzorem na poslední zobrazený záznam. Pokusy o aktualizaci řadí čas a ID, akvizice a generace interní sekvence. Stránka zobrazuje nejvýše 25 řádků, jeden další řádek určí dostupnost starší stránky.

## Zkratky a vydání

Ctrl+F zaměří vstup v knihovně, hledání a mapovacím editoru. Enter spustí jednoduché hledání nebo otevře vybraný detail podle zaměření. Ctrl+Enter spustí víceřádkové hledání. Escape ruší vhodnou práci nebo zavře dialog. Rozhraní používá kontextové nabídky tabulek a stromů.

Předávací Release Windows x64 je v `artifacts/current/RadimHub.Shell.exe` s přibaleným izolovaným workerem a jeho runtime. F6 je předání k review bez vydání nových verzí komponent. [Cílené testy a vizuální evidence](evidence/xml-feed-explorer-phase-f6/README.md)
