# XML Feed Explorer F4 – mapování a sémantické schéma

Sekce **Mapování** obsahuje přehled registrovaných feedů, správu společného schématu a editor konkrétní revize. Přehled rozlišuje potvrzenou revizi použitou v aktivní generaci, revizi nastavenou v aktualizační politice a poslední potvrzenou revizi bez takové vazby. Kompatibilitu přebírá z ověření aktualizačního enginu pro stejnou revizi a hash, pokud je dostupné. Strukturální porovnání otevřeného snapshotu je k dispozici v editoru.

## Společné schéma

Skupina má GUID, zobrazovaný název a pořadí. Pole má vlastní GUID, strojový název, název, popis, skupinu a pořadí, sémantickou kategorii, datový typ, volitelnou cílovou jednotku, povinnost, násobnost a aliasy. Schéma lze začít prázdné nebo jednou založit s 39 produktovými poli v deseti skupinách. U identifikátorů včetně EAN, SKU a TARIC zachovává text počáteční nuly. Logistická pole nabízejí metry a kilogramy. Galerie, dokumentace a parametry přijímají více hodnot.

Přejmenování, změny popisu, aliasů a přesuny zachovávají GUID. Správce ukazuje dotčené feedy, mapovací profily, počet revizí a aktivní indexy. Při změně významu používaného pole uživatel výslovně vytvoří novou definici. Dostane nové GUID a odkaz na archivovaného předchůdce. Typ, jednotka, násobnost, povinnost a kategorie historických vazeb zůstávají dohledatelné. Nepoužívané pole lze odstranit, používané archivovat. Změna schématu nespouští indexaci.

Migrace katalogu z verze 6 na 7 přidává tabulky skupin, polí, volby výchozího schématu a složených klíčů. DDL běží ve stávající transakci katalogu. Migrace zachovává identifikátory feedů, snapshotů, strukturální historie, revizí a generací. Historické pole mimo společné schéma se zobrazuje v revizi se svým původním GUID. Při migraci se schéma automaticky nepřiřazuje podle podobného názvu.

## Editor a indexace

Vyberte snapshot registrovaného feedu a případně spusťte analýzu. `FeedMapping.ProfileSnapshotAsync` načte záznam akvizice a použije archivovaný strukturální profil nebo analýzu v izolovaném workeru. Zdrojový strom načítá větve při rozbalení, velké skupiny potomků po dávkách a omezuje vyhledávací výsledek. Záznamovou cestu lze vybrat z návrhů `MappingRules.Propose`, převzít ze stromu nebo zadat ručně. Při změně cesty editor znovu prověří relativní selektory.

Přetažení elementu nebo atributu na prázdné cílové pole uloží vazbu v otevřeném konceptu. Stejný uzel lze přiřadit k dalším polím. Přetažení na namapované pole vyžaduje rozhodnutí o nahrazení selektoru a zachovává ostatní parametry vazby. Volná plocha otevře formulář nového společného pole, které vznikne až po potvrzení. Editor používá selektory s prefixy vázanými na URI. Ruční editor podporuje podmnožinu selektorů enginu včetně atributů, podmínek na atributu či přímém potomkovi a `[last()]`.

Návrhy vycházejí z aliasů v `SchemaDiff.Suggest` a hodnotí je podle odhadnutého typu, četnosti a násobnosti. Alternativy zůstávají viditelné do přijetí nebo skrytí. V detailu vazby lze upravit způsob extrakce, povinnost, limity násobnosti, výběr hodnot, kulturu a pořadí podporovaných transformací. Výstup `Unit` s číselným cílem má prázdnou textovou příponu. Cílová jednotka je evidována definicí pole a převodní faktor zadává uživatel.

`FeedMapping.PreviewSnapshotAsync` používá `MappingMode.Preview` v izolovaném workeru. Náhled vrací až osm přesně určených pořadových čísel, původní a interpretované hodnoty, informaci o více hodnotách a diagnostiku. Worker ověřuje celý snapshot včetně hashe. Posunutí náhledu může proto u velkého dokumentu čekat na nový průchod. Změna vazby, výběru či rozsahu zruší zastaralý náhled. Snapshot je ke čtení uzamčen po dobu práce workeru. Metadata a náhled nezakládají položky v TaskService. Strukturální analýza, potvrzení a změny konfigurace jsou v TaskService dohledatelné.

Koncept lze uložit, zahodit, založit z potvrzené revize nebo převzít z jiného feedu se stejnými GUID. Potvrzení vyžaduje validní selektory, potřebné cesty, povinná pole, kompatibilní definice a úspěšný omezený náhled na zvoleném snapshotu. Potvrzená revize je neměnná a uchovává důkaz ze stávajícího potvrzovacího mechanismu katalogu. Pro budoucí použití v sémantické indexaci je v historii samostatná akce, která zapisuje `UpdatePolicy` přes katalog. Platí existující staging, Review a atomická aktivace. Složený klíč může zahrnout až osm mapovaných polí v určeném pořadí. Náhled používá stejný výpočet klíče z původních XML hodnot jako index. Ověřuje prázdné hodnoty, násobnost a duplicity ve zvolených záznamech. Identitu fyzických záznamů a kvalifikaci indexu dál zajišťuje stávající indexovací engine.

Záložka **Strukturální změny** používá `SchemaDiff.Compare` pro dva uložené strukturální profily. Zobrazuje přidané a chybějící cesty, změny typu, násobnosti a dotčené vazby včetně nejistoty zjištění.

## Přenos konfigurace

Schéma i jeden mapovací profil mají JSON formát verze 1. Pro přenos do prázdného katalogu importujte nejdříve společné schéma. Profil obsahuje konfigurační selektory, příslušné definice významu polí a složený klíč. Při konfliktu prezentace lze potvrdit úpravu schématu nebo v importovaném profilu použít místní názvy. Konfliktní profil lze po výslovném souhlasu otevřít jako koncept bez dotčených vazeb a součástí klíče. Konfliktní import schématu se zastaví atomicky.

JSON přenos nepřebírá zdroje, přihlašovací údaje, aktualizační politiku, důvěryhodnost, potvrzení ani hodnoty a obsah snapshotů. Před exportem se kontrolují konfigurační hodnoty obsahující síťové adresy a souborové cesty. Profil s privátním jmenným prostorem nelze tímto formátem exportovat. Historická mapování bez přiřazení ke společnému schématu lze otevřít, profilový export vyžaduje explicitní nahrazení historických vazeb společnými poli.

## Rozsah ověření a omezení

Použitý worker, fyzická identita indexu, akviziční adaptéry a F3 prohlížeč navazují na schválenou kvalifikaci předchozích etap. Nové ověření pokrývá transakční migraci, revize a indexové vazby, skutečný náhled, strukturální rozdíly, import a export, obě barevné varianty a rušení práce. Profil má limit enginu 32 namapovaných polí a 32 namespace aliasů. Jeden cíl používá jeden selektor, který může vracet více uzlů. Odlišné selektory se při přetažení nespojují.

Plná regresní sada, ostatní moduly, plošná kvalifikace dodavatelů a velké benchmarky zůstaly mimo cílené ověření F4. Výsledky a snímky jsou v [evidenci F4](evidence/xml-feed-explorer-phase-f4/README.md).

Release Windows x64 je v `artifacts/current/RadimHub.Shell.exe`. Publikace přikládá `XmlWorker/RadimHub.XmlWorker.exe` s vlastním runtime. Vývojová etapa je určena k nezávislému review a nevyžaduje vydání nové verze komponent.
