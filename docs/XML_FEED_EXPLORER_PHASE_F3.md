# XML Feed Explorer – F3 Universal XML Viewer

Prohlížeč XML otevírá samostatné XML, schválené síťové soubory a URL, ZIP, GZIP a dostupné snapshoty registrovaných feedů. Soubor lze přetáhnout do pracovní plochy. Dialog pro zdroj používá pravidla B1 včetně explicitního schválení citlivých konfigurací. Přihlašovací údaje ad-hoc relace existují v paměti po dobu přenosu. Historické snapshoty jsou v dialogu stránkované.

## Navigace a formát zobrazení

- Izolovaný worker v jednom průchodu stávajícím `XmlEngine` vytvoří profil a po blocích předá události a identity úplných cest. Výsledek se použije až po ověření otisku, délky a ukončení workeru.
- Události a bloky offsetů se zapisují do dvou dočasných souborů. Na cestu připadá rozpracovaný blok 256 pozic a adresář uložených bloků. Pořadové číslo instance se tak převádí přímo na její pozici ve výřezu. Změna stránky, výběr sloupců, zobrazení detailu a přechod na poslední záznam používají stejnou relaci.
- Strom zobrazuje unikátní cesty. Potomky doplňuje při rozbalení, uvádí četnosti a nabízí výřez prvního výskytu. Úplná cesta zapisuje URI jmenného prostoru jako `Q{URI}` a přehled používá zkratky `ns1`, `ns2` s legendou ve statistikách. Návrhy cesty k záznamům používají `MappingRules.Propose`. Každý element lze zvolit ručně.
- Virtuální tabulka zpřístupňuje nejvýše 25 instancí současně a až 24 zvolených polí. Buňky ukazují první hodnotu a počet opakování ve výřezu. Rozlišují prázdnou hodnotu, chybějící hodnotu a neznámý výsledek zkráceného výřezu. Více buněk lze kopírovat jako TSV s uvozovkami. Texty rozpoznatelné jako vzorce se při hromadném kopírování opatří apostrofem.
- Detail zachovává text hodnot získaný XML parserem. Náhled má nejvýše 512 uzlů a 64 KiB událostí na výřez, hodnota může obsahovat nejvýše 4 096 jednotek UTF-16. Omezení je viditelné. XML záložka přepíná mezi rekonstruovaným výřezem a původním textem z prvních 48 KiB dokumentu. Rekonstrukce odsazuje elementy a může přidat deklarace pro zděděné jmenné prostory.

## Relace a limity

Otevření a analýza jsou úlohy Shellu. Běžná navigace je sledovaná pouze modulem. Změny dokumentu a cesty ruší starší operaci a před použitím výsledku se ověřuje její platnost. Ukončení modulu čeká na přenos, worker a čtení cache. Dočasné soubory mají příznak `DeleteOnClose` a relace má diskový rozpočet i rezervu volného místa.

Lokální XML je otevřené pouze ke čtení s ochranou proti změně a smazání. Výslovně otevřený místně dostupný cloudový soubor může použít residentní Cloud Files handle s příznakem pro otevření bez stažení. Síťové a archivní adaptéry zachovávají dosavadní kontrolu cest. Registrovaný snapshot drží ověřený handle po dobu zobrazení. Retence nejdříve získá výhradní právo k odstranění souboru. Otevřený snapshot zůstane publikovaný a může být uklizen po zavření relace.

Limit XML je 2 GiB. Worker má dále limity zpracování, paměti, cest, uzlů a objemu přenášených událostí. Výřezy jsou omezené i u dokumentů s jednotlivými velmi velkými záznamy. Zdrojová záložka ukazuje začátek dokumentu. Náhodný přístup v tabulce je dostupný po prvním průchodu dokumentem.

## Ověření a publikace

[Cílené scénáře, výsledky a vizuální evidence](evidence/xml-feed-explorer-phase-f3/README.md) používají syntetické fixture a jedno vyhrazené měření nad referenčním feedem. Vizuální návrh navazuje na [F1.1](evidence/xml-feed-explorer-phase-f1-1/README.md). Kvalifikace bezpečnostních adaptérů a předchozích částí modulu vychází z [B1](evidence/xml-feed-explorer-phase-b1/README.md), [E1](evidence/xml-feed-explorer-phase-e1/README.md), [F2](evidence/xml-feed-explorer-phase-f2/README.md) a [F2.1](evidence/xml-feed-explorer-phase-f2-1/README.md).

Release pro Windows x64 je v `artifacts/current/RadimHub.Shell.exe` s přibaleným workerem a jeho runtime. Etapa je předáním k review a nevyžadovala samostatné vydání ani zvýšení verzí.
