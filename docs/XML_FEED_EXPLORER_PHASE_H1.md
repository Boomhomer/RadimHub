# H1 · Knihovna, zdroje a Prohlížeč XML

## Přehled a knihovna

- **UX-001** Pruh Přehledu obsahuje metriky a dostupná upozornění. Kliknutí na konkrétní problém používá identitu feedu z katalogu a otevře Historii, Indexaci nebo Aktualizace podle výsledku. Souhrn nezkontrolovaných strukturálních rozdílů otevře jejich přehled v Analýze.
- **UX-006** Knihovna a seznamy zdrojů zobrazují název souboru nebo hostitele. Bezpečná úplná cesta je dostupná v tooltipu a detailu. Sloupce mají pevnou výchozí šířku, ruční změna a uložené rozložení se používají dál.
- **UX-008** Šipky v detailu mění pořadí přímo přes revizi definice v katalogu. Záznamy zdrojů mají stejné identity a vazby na přístupové údaje. Při souběžné editaci se vyžaduje čerstvá revize. Stávající pravidla invalidace se nadále používají pro skutečně změněné konfigurace.

## Registrace a zdroje

- **UX-002** Úspěšně otevřený soubor nebo URL má akci **Do knihovny…**. Otevírá stávající editor s předvyplněným zdrojem. Přímá registrace v Prohlížeči porovnává adresu s Knihovnou. Pokud má stejná veřejná adresa sloužit pro záměrně odlišné varianty s různou chráněnou query, lze je založit výslovně v Knihovně. Akce se u katalogových snapshotů nezobrazuje.
- **UX-003** Vložení kompletní HTTPS adresy nabízí oddělit query do maskovaného pole na záložce Citlivé údaje. Přístupové údaje v autoritě, fragment a nepovolený způsob přenosu podléhají validaci. U platné escapované query se zachovávají pořadí, opakování parametrů, plus i přesný zápis procentního kódování. Existující DPAPI obálka ukládá query mimo běžnou konfiguraci. Starší ručně uložené hodnoty, které potřebují dodatečné URL kódování, používají dřívější cestu UriBuilder.
- **UX-004** Po uložení nové registrace je možné otevřít potřebná schválení a potvrdit první stažení. Uložený feed bez pokusu a snapshotu má stav **Čeká na první stažení**. Fronta pouze potvrzuje přijetí požadavku. Ověřený výsledek se zobrazuje v Knihovně, v Úlohách a v Historii. Volby Uložit a zkontrolovat a Uložit a aktualizovat potvrzují operaci již v editoru.
- **UX-007** Prioritní zdroje představují alternativní umístění stejných logických dat. Volitelná kontrola v editoru a detailu využívá dočasnou relaci Prohlížeče, jeho izolovaný worker a existující porovnání struktur. Ověřený snapshot primárního zdroje má přednost, pokud odpovídá jeho ID. Výsledek rozlišuje shodný obsah, kompatibilní strukturu, rozdíly a nedokončené ověření. U chráněných rozpracovaných zdrojů provádějte kontrolu až po uložení a vyřešení schválení. Kontrola nemění katalogová pozorování, aktivní snapshot ani index.
- **UX-009** Katalog odlišuje interaktivně ukládanou definici od importu podle použité operace. Nově importovaný zdroj vyžaduje schválení, pokud katalog nemá dříve schválenou totožnou místní definici. U ručně uložené běžné veřejné HTTPS adresy nebo běžného místního souboru představuje schválení její přesná definice. Privilegované síťové volby, veřejné HTTP, privátní adresy a přesměrování zůstávají pod výslovným schválením. DNS/IP kontrola skutečného cíle, TLS a pravidla přenosu tajemství zůstávají v existujícím adaptéru.

## Normalizace a Prohlížeč XML

- **UX-011** Dialog kombinovaných rozměrů zachovává předvolby x, × a středník. Vlastní doslovný oddělovač přijímá 1 až 32 znaků včetně významných mezer. Validátor odmítá zakázané řídicí a neplatné XML znaky. Paměťový model mapování a normalizace se nemění. Starší oddělovače používají stejná pravidla.
- **UX-012** Záložka XML nabízí výřezy po 1, 5, 10, 25, 50 nebo 100 záznamech. Přechází mezi skupinami podle skutečně zobrazených ordinalů. Výsledek je omezen 256 Ki znaků a osmivteřinovou lhůtou a čte jeden záznam z cache najednou. Stávající limit výřezu je 64 KiB událostí a 512 uzlů na záznam. Kopírovaný text nese označení rekonstrukce a omezeného zobrazení. Původní režim má úplný zdroj u dokumentů do 48 KiB a označený začátek u větších.
- **UX-013** Prohlížeč vizuálně odlišuje typy uzlů a násobnost, ukazuje počty odděleně a zobrazuje namespace-aware cestu. Vyhledává v již ověřeném profilu a nabízí prvních 64 odpovídajících cest. Větev se načítá po 128 uzlech. Strom umožňuje rozbalit vybraný uzel, sbalit vše a skrýt text() bez dopadu na obsah výřezu. Ukázka používá první výskyt a označuje nedostupnost nebo omezení. Strom Mapování si ponechává stávající ovládání cest a drag-and-drop.

H1 používá stávající dělené tlačítko UX-005. Detail feedu dál neobsahuje nadbytečnou akci z UX-010. Produktové verze se při této vývojové etapě nemění.

## Cílené ověření

Ověřovací build je Release Windows x64 v `artifacts/current/RadimHub.Shell.exe`. Publikace obsahuje izolovaný x64 worker s vlastním runtime v `XmlWorker/`. Scénář H1 čte SHA přímo ze spuštěné sestavy. Tato dokumentace a obrazová evidence navazují na ověřený zdrojový commit `24cff0f86fa84c3ff9e4c6c88d3ade37c4fbbc5d`.

| Scénář | Ověřené chování |
| --- | --- |
| `H1Journey` v publikovaném Shellu | Kontextový odkaz otevře historii správného feedu. Změna priority zachová záložku i identitu zdroje a projeví se při další akvizici. Kontrola alternativy vypíše strukturální rozdíly. |
| Registrace v `H1Journey` | Lokální soubor a URL místního testovacího serveru lze vložit z Prohlížeče do editoru. Ověřeno úspěšné první stažení, odložení, explicitní schválení chráněného zdroje a zamítnutí neplatného XML bez snapshotu. Editor odděluje přesně escapovanou HTTPS query do maskovaného pole. Export ji neobsahuje. |
| Prohlížeč a rozměry v `H1Journey` | Ověřen celý malý XML dokument, předchozí a další skupina, zrušení, omezení textu a označení kopírované rekonstrukce. Profil obsahoval přes 1 500 cest a 110 záznamů, atributy, namespaces a pomocné uzly. Ověřeno hledání, první výskyt, rozbalení, sbalení a skrývání text(). Dialog oddělovače odmítá prázdnou hodnotu a ukládá ` - ` včetně mezer. |
| `h1-sources` | Skutečný lokální TLS přenos se zachovaným pořadím parametrů, opakovanými klíči, plus a zápisem `%xx`. Ověřeny DPAPI, rozlišení ručního uložení a importu, zamítnutí privátního cíle u běžného zdroje, pravidla HTTP a přesměrování a porovnání alternativního zdroje bez změny uloženého snapshotu. |
| `h1-dimensions` a `f62` | Tři předvolby, `271mm x 40mm x 53mm`, doslovné oddělovače se speciálními znaky a mezerami, starší konfigurace a integrační ověření normalizace se skutečným workerem. |
| `UpdateSplitJourney` ve dvou procesech Shellu | Všechny rozsahy, filtry, neplatné rozsahy, nový feed bez snapshotu, čtyři pokročilé režimy, stav fronty, oba motivy a obnova rozsahu po restartu. |
| `StructureJourney` v publikovaném Shellu | Kontextový odkaz na nezkontrolované strukturální změny, seznam filtrovaný z Knihovny, detail, přechod do dotčeného Mapování a aktualizace souhrnu po kontrole a opětovném otevření katalogu. |

Vizuální kontrola proběhla na 96 DPI při rozměrech pracovní plochy 1440 × 900 a 1200 × 805. Oba dostupné displeje mají 96 DPI. Vyšší fyzické škálování, systémová schránka a drag-and-drop v nezměněném stromu Mapování nebyly součástí tohoto běhu. Automatizace přímo volá obsluhu rozdělení vložené adresy a samostatně ověřuje text XML připravený ke kopírování. Použita byla syntetická data. Kompletní regrese a historické benchmarky se nespouštěly.

Snímky publikovaného Shellu jsou v [obrazové evidenci H1](evidence/xml-feed-explorer-phase-h1/README.md).
