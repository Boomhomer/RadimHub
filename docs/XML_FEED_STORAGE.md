# Vlastnictví a konzistence dat

## Aktuální verze katalogu

Katalog `library/feed.db` v datové složce modulu má aktuálně user_version 12
(`src/RadimHub.XmlFeeds/Catalog.cs`). Migrace probíhají v jedné transakci
postupně od nalezené verze. Verzi vyšší než 12 nebo cizí `application_id`
katalog odmítne. Migrace nejsou zpětné: starší aplikace novější katalog
neotevře, proto se před prvním spuštěním novější verze zálohuje.

| Migrace | Obsah |
| --- | --- |
| 1 → 6 | Popsáno níže: schválení zdrojů, mapování, pozorování, index, aktualizace a retence |
| 6 → 7 | Sémantické schéma ([F4](XML_FEED_EXPLORER_PHASE_F4.md)) |
| 7 → 8 | Jednotka indexované hodnoty |
| 8 → 9 | Monitoring strukturálních změn ([G3.1](XML_FEED_EXPLORER_PHASE_G3_1.md)) |
| 9 → 10 | Dopady strukturálních změn ([G3.1 hardening](XML_FEED_EXPLORER_PHASE_G3_1_HARDENING.md)) |
| 10 → 11 | Produktové parametry v indexu ([H2](XML_FEED_EXPLORER_PHASE_H2.md)) |
| 11 → 12 | Pole záruky v existujícím sémantickém schématu ([H3](XML_FEED_EXPLORER_PHASE_H3.md)) |

## Katalog mapování a pozorování

Schéma 6 bylo stavem po etapě E. Migrace 5 → 6 přidává členství záznamů, aktualizační audit, politiky a evidenci fyzické dostupnosti snapshotů. [Aktualizace a retence](XML_FEED_UPDATES.md) Migrace 4 → 5 doplňuje obnovitelné tabulky indexu, vyhledávání a krátkodobé připnutí. Popis skutečných tabulek, vlastnictví a přepnutí generací je v [dokumentaci indexu](XML_FEED_INDEXING.md). Migrace 3 → 4 přidává prázdnou evidenci akvizic, pozorování, mapovacích kontextů a přechodů. Původní profily a porovnání verze 3 jsou zachované. Pád transakce nebo chyba DDL vrátí celou migraci. Novější neznámou verzi katalog odmítne.

MappingProfiles váže stabilní ProfileId na feed. MappingRevisions vynucuje unikátní dvojici profilu a pořadového čísla. Každá revize má vlastní UUID a úplnou definici včetně stabilních FieldId. Strukturální historie má vlastní UUID a unikátní klíč (FeedId, SHA-256, verze algoritmu). Záznam může přežít odstranění fyzického XML i všech budoucích indexů. Porovnání identifikuje předchozí a současné pozorování a volitelnou mapovací revizi. Opakované ověření stejných bajtů kontroluje shodu uložených statistik. Výslovné smazání feedu smaže jeho vlastní definice a historii.

Každá úspěšná akvizice od verze 4 dostane v téže transakci UUID a vzestupné pořadí v rámci feedu (FeedAcquisitions). Analýza si při otevření zapamatuje tuto akvizici. Po ověření XML uloží StructureObservations dvojici UUID akvizice a verze algoritmu s odkazem na neměnný profil, časem pozorování a případnými ObservationRevisions. Opakovaná analýza může vrátit vzorky podle požadavku volajícího. První uložený profil zůstává neměnný.

ObservationChanges ukládá rozdíly mezi sousedními analyzovanými akvizicemi téhož feedu a algoritmu. Při pozdním dokončení se v jedné transakci přepočte vstupní přechod a přechod k bezprostřednímu následníkovi. `Observations` vrací pořadí i při opakovaném obsahu. `Changes` zahrne starý archiv bez UUID akvizic a poté jeden výsledek na skutečný přechod. Pokud rozdíl vyjde ve více revizích, tento souhrn vybere nejnižší UUID revize v ordinálním řazení. `ChangesForRevision` zpřístupňuje konkrétní mapovací kontext. `LegacyComparisons` vrací samotný archiv. Poslední úspěch z verze 3 lze stále analyzovat. Nová chronologie začíná u akvizic s doloženým UUID.

JSON verze 3 nese audit potvrzení a volitelnou historii včetně časů, pořadí a revizí pozorování. Nové revize z cizí zálohy se obnoví jako místní koncepty bez potvrzení. Opakovaný import shodné revize zachová místní důkaz. Volba includeHistory platí samostatně pro export i import. Export vynechává vzorky hodnot. Strop zálohy je 4 miliony znaků, s historií 32 milionů. Obnova přepočte přechody v jejich pořadí, rozporné identity nebo obsazené pořadí jiné akvizice vrátí celou transakci. Archivní rozdíly ověřuje původní metodou C. Import přijímá také verze 1 a 2 a zachovává místní pravidla pro síťová oprávnění z B1. [Mapování a historie](XML_FEED_MAPPING.md)

## Fyzická retence snapshotů

Schéma 6 eviduje dostupnost a záměr odstranění v SnapshotFiles. Implementace používá koordinované zámky, kontrolu původního handle a smazání pomocí téhož handle. Výsledek obnoví idempotentně i po pádu mezi smazáním a potvrzením. Při rušení SQL úklidu zůstane v Deleting pouze nedokončená generace a čekající záměry chrání sdílená těla. Počítají se i samostatně potvrzené dávky. Zápisy údržby potřebují základní rezervu svazku a mohou využít uvolněné stránky i tehdy, když rozpočet přenosu nebo nového indexu nestačí. [Aktuální politika retence a ochrana referencí](XML_FEED_UPDATES.md)

### Návrhová východiska D1

Ve schématu 5 má i generace ve stavu Deleted povinnou FK `FeedGenerations.hash → Snapshots.hash`. Tím lze uchovat identitu, velikost, původní počty, čas, stav a bezpečnou diagnostiku pokusu po odstranění indexovaných řádků. Odstranění řádku Snapshots by porušilo FK. Odstranění privátního souboru XML je samostatná operace. FeedAcquisitions uchovává hash, UUID a pořadí. StructureObservations odkazuje na akvizici a profil, ObservationRevisions a přechody zachovávají mapovací kontext. Historické hashe a důkazy potvrzení revizí musí přežít úklid.

Návrh pro E má tyto kroky.

1. Ponechat Snapshots jako registr identity a délky. Evidovat dostupnost fyzického souboru a žurnál záměru pro konkrétní hash. `OpenSnapshotAsync`, zálohy, opětovná publikace a HTTP 304 musí umět rozpoznat chybějící soubor. Po 304 bez dostupných bajtů je nutné získat celé tělo a před zpřístupněním opět ověřit hash.
2. Kandidáta vybírat podle všech feedů sdílejících hash. Chránit poslední použitelný snapshot feedu, platné validátory, Building a Ready, aktivní generace, všechny platné GenerationPins, otevřené čtenáře, probíhající akvizice, zálohy a WorkFiles. Retired lze uvolnit podle politiky až po skončení posledního připnutí. Zápis pinu a výběr kandidáta musí sdílet synchronizaci. Samotné stáří souboru ani stav Deleted jedné generace nestačí.
3. Pod společným zámkem publikace, indexace a retence v transakci znovu ověřit reference a uložit záměr. Do jeho vypořádání musí nové otevření nebo pin záměr zrušit či vyčkat. Pod tímto zámkem ověřit skutečný kořen, vlastnictví fyzického souboru, identitu otevřeného handle, délku a hash. Přesunout výhradně soubor modulu do privátní karantény na stejném svazku. Potvrdit nedostupnost v katalogu a poté dokončit odstranění. Po pádu obnovit soubor nebo dokončit záměr podle trvalého stavu a znovu zkontrolovaných referencí. Zdroj definovaný uživatelem leží mimo tento postup.
4. Ověřit souběh přepnutí generací, pinů, opětovné akvizice téhož hashe i obnovu po pádu na každé hranici. Vyzkoušet také načtení historie, revizí a auditu po fyzickém úklidu.

Odstranění indexovaných řádků vrací stránky do SQLite freelistu. Další sestavení je může využít při zachování velikosti souboru DB. WAL se vyhodnocuje samostatně. V E použít běžný PASSIVE checkpoint s ohledem na čtenáře, TRUNCATE plánovat až po uvolnění čtenářů a koordinaci zapisovačů. Fyzickou kompakci VACUUM nabídnout v servisním okně s ověřeným volným místem pro pracovní kopii a výhradním přístupem. D1 dodává návrh a měření znovu využitelného místa.

## Životní cyklus katalogu pro E/F

`FeedCatalog.OpenTimings` měří kontrolu cest, otevření SQLite, pragmata připojení, schéma včetně případné migrace, quick_check, foreign_key_check a commit s ověřením režimu WAL. Běžná operace již používá krátké spojení s vypnutým poolingem. Pro každý datový kořen má budoucí modul při inicializaci na pracovním vlákně jednou vytvořit plně ověřenou instanci katalogu a tu sdílet mezi operacemi. Souběžnou první inicializaci serializovat. Po obnově, změně identity či schématu DB, havárii nebo podezření na poškození znovu vyžadovat plné ověření před přijetím práce. Po ukončení instance končí i platnost jejího ověření. Rozklad latence včetně podmínek OS cache uvádí [měření D1](evidence/xml-feed-explorer-phase-d1/README.md).

## Implementované úložiště fáze B

FeedCatalog používá absolutní privátní kořen od volajícího. Před otevřením ověří pevný lokální svazek a odmítne reparse pointy. Katalog v library/feed.db používá application_id 0x52484642 a od B1 user_version 2. Přechod z verze 1 vytvoří žurnál, nastaví síťové výjimky bez doloženého původu k opětovnému schválení, odebere příslušné validátory a změní revize dotčených feedů v jediné transakci. Při otevření se kontroluje quick_check, foreign_key_check a skutečný návrat WAL. Každé krátkodobé spojení má foreign_keys, synchronous FULL a vypnuté trusted_schema i pooling. Neznámá verze nebo poškození akvizici zastaví.

| Tabulka fáze B | Význam |
|---|---|
| Feeds | UUID, konfigurace, revize definice, odkaz na poslední získaný snapshot, poslední úspěšná akvizice a oddělený čas/stav posledního pokusu |
| FeedSources | stabilní UUID, FK na feed, unikátní priorita v rámci feedu a serializovaná ověřená veřejná definice s případným odkazem na DPAPI obálku |
| FeedGroups, FeedGroupMembers | pojmenovaná skupina a dvojice FK s kompozitním primárním klíčem a kaskádou při odstranění |
| Snapshots | hash rozbalených bajtů jako sdílený klíč a přesná délka |
| Validators | SourceId, FK na ověřený hash, otisk skutečného koncového URI, ETag a poslední modifikace |
| WorkFiles | UUID staging souboru, identita získaná z otevřeného handle (svazek, file ID, čas vytvoření), zamýšlený SHA-256 a diagnostický stav |

Krátké DB transakce dovolují čtení katalogu během přenosu. Exkluzivní souborový lease staging/acquisition.lock v B serializuje akvizice a úklid pro jeden katalog i mezi procesy. Výhodou je jednoznačné vlastnictví stagingu a deterministické zveřejnění při souběhu stejných hashů. Cenou je čekání různých feedů na jeden přenos. Aktualizace konfigurace může probíhat souběžně. Úspěšný commit vyžaduje původní revizi definice. Staging má vlastní UUID názvy a soubory jsou otevřeny pouze knihovnou. Před porovnáním či zveřejněním se flushnou, komprimovaný vstup je rozbalen do druhého pracovního souboru.

Staging se registruje podle otevřeného handle ihned po vytvoření souboru. Před přesunem do snapshots/HASH.xml se do WorkFiles zapíše zamýšlený hash. Jediná transakce dokončí registraci snapshotu, validátor i poslední úspěch a vyřadí dokončenou publikaci ze žurnálu. Podmínka na revizi feedu chrání souběžnou editaci. Oprava známého poškozeného snapshotu z ověřených bajtů uchová předchozí obsah ve staging/quarantine jako *.replaced. Platný katalogový objekt může sdílet více feedů.

RecoverAsync pod exkluzivním lease označí Running jako Interrupted. Při úklidu porovnává identitu otevřeného souboru se žurnálem a provádí odstranění nebo přesun stejným handle. Vlastněný osiřelý objekt se shodným hashem lze odstranit, poškozený se přesune pod deterministické jméno v karanténě. Při opakování lze dohledat výsledek i po přerušení mezi přesunem a zápisem diagnózy. Známý poškozený nebo chybějící cíl rozpracované publikace dostane stav KnownCorrupt nebo KnownMissing. Neznámý cíl, zaměněný staging nebo konflikt v karanténě vyžaduje kontrolu vlastníkem.

RecoveryFindingsAsync vrací stav žurnálu, staging bez doloženého původu, uchované náhrady a staré *.pending značky. U staré značky diagnostika pod lease ověří přítomnost a hash cíle a rozliší katalogový a nezařazený objekt. Značka i soubor zůstanou dostupné ke kontrole. Pád mezi vytvořením a registrací stagingu může zanechat takový nezařazený soubor. Ruční kontrola má počítat s místem pro karanténu a s časem na ověření velkých souborů. [Vypořádání review B1](XML_FEED_EXPLORER_PHASE_B1.md)

Kořen musí být přístupný jen oprávněnému účtu. Privátní podstromy jsou vyhrazené pro modul. DPAPI nešifruje samotné zdrojové XML. JSON je konfigurační export bez snapshotů, historie pokusů, validátorů, soukromých URL nebo obálek. Při obnově autentizovaného zdroje znovu propojit secret. B ponechává historicky úspěšné objekty a DPAPI obálky na disku. Retence po odstranění feedu musí později respektovat sdílení a připnuté čtenáře. Následující širší model popisuje také budoucí etapy. [Implementace B](XML_FEED_EXPLORER_PHASE_B.md)

Veškeré vlastní soubory modulu vznikají pod ModuleContext.DataDirectory. Cesty uživatele a UNC jsou pouze vstupy, export či záloha mimo kořen vyžaduje uživatelskou volbu cíle. Pracovní soubory sondy jsou syntetické a patří do artifacts/xml-probe.

| Podstrom | Obsah a životnost |
|---|---|
| settings/ | verzované preference UI a limity, atomická náhrada JSON |
| library/feed.db | autoritativní katalog, mapování, historie a logicky oddělené obnovitelné indexové tabulky; jedna lokální WAL databáze pro atomickou změnu ukazatele |
| snapshots/ | neměnné bajty rozbaleného XML pojmenované SHA-256; sdílení při shodném obsahu |
| staging/ | náhodné pracovní názvy a manifesty vlastněných pokusů o aktualizaci |
| secrets/ | obálky Windows DPAPI CurrentUser, ACL aktuálního uživatele, v definici jen náhodné ID |
| diagnostics/ | rotované počty, doby, kódy chyb, ID operací; výjimky před hlášením sanitizovat |

## Relační model

Následující původní návrh popisuje také budoucí Update Engine. Konkrétní schéma 5 a jeho rozdíly v pojmenování klíčů uvádí dokumentace indexu výše. Zapnout foreign_keys na každém spojení. ID entit jsou UUID, technické ID řádku hodnoty je INTEGER PRIMARY KEY pro vazbu na FTS5. Generace i verze mapování jsou po zveřejnění neměnné.

| Tabulka | Identita, vazby a pravidla |
|---|---|
| Feeds | FeedId PK stabilní i po přejmenování, Name, Enabled, Schedule, ActiveGenerationId nullable; složený FK (FeedId,ActiveGenerationId) brání aktivaci cizí generace |
| FeedSources | SourceId PK, FeedId FK, Kind, sanitizovaná Location, SecretId, Priority, Validator; UNIQUE(FeedId,Priority) |
| FeedGroups / FeedGroupMembers | GroupId PK, Name; složený PK(GroupId,FeedId), oba FK |
| FeedGenerations | GenerationId PK, FeedId FK, UNIQUE(FeedId,GenerationId), SourceId, SnapshotHash, ByteLength, ProfileRevisionId, Mode, State, CreatedUtc, ExpectedPrevious; nejvýše jedna připravovaná generace na feed |
| MappingProfiles | ProfileRevisionId PK, ProfileId, FeedId, Revision, RecordSelector, namespace bindings; UNIQUE(ProfileId,Revision), publikované revize pouze pro čtení |
| MappingFields | PK(ProfileRevisionId,FieldId), stabilní FieldId, název, kategorie, relativní výraz, cardinalita, politika délky |
| Records | PK(GenerationId,Ordinal), volitelný BusinessKey s neunikátním indexem; ordinal je pořadí vybraného record selectoru, duplicity klíče jsou legální |
| StructurePaths | PathId PK, GenerationId, ParentId, Kind, NamespaceUri, LocalName; unikátní segment pod rodičem v generaci, explicitní kořenový sentinel, rodič téže generace, počty přítomnosti a opakování |
| IndexedValues | ValueId PK, GenerationId, RecordOrdinal, PathId, FieldId nullable, Occurrence, RawText, SearchText; FK na záznam a cestu stejné generace, FieldId musí patřit její revizi; vícenásobnost daná pořadím v dokumentu |
| SchemaSnapshots | SchemaId PK, FeedId, ObservedUtc, SnapshotHash, verze algoritmu, samostatný profil kanonických cest, četností a vzorkovacího rozsahu; vlastní úplná data bez FK do indexu |
| SchemaChanges | ChangeId PK, dvojice SchemaId téhož feedu, kanonická cesta, typ, závažnost a důvod; samostatná retence historie |
| UpdateHistory | AttemptId PK, FeedId, čas, SourceId, base/target UUID jako auditní hodnoty, výsledek, počty, bezpečný kód chyby |
| ValueFTS | FTS5(SearchText), rowid = ValueId; zapisovat/mazat ve stejné transakci s IndexedValues, přestavitelné z hodnot |

Strukturální režim ukládá jen cesty, statistiky a lokátory. Selektivní ukládá výskyty vybraných cest. Sémantický používá potvrzené mapování FieldId a kategorii. Kompletní zahrnuje všechny povolené texty a atributy včetně vícenásobnosti; předem odhadnout prostor z pilotní dávky, při překročení kvóty atomicky zamítnout generaci. Texty nekonvertovat automaticky na čísla; normalizace pro hledání je druhý sloupec. FTS jen pro povolené vyhledatelné hodnoty. B-tree na (SearchText,GenerationId), (FieldId,SearchText,GenerationId) a (GenerationId,RecordOrdinal). Hromadný dotaz spojuje tabulku hledaných výrazů a vybraných FeedId s aktivními generacemi ve stejné čtecí transakci. Parametrizace SQL, literalizace FTS syntaxe pro běžné vstupy, omezený počet výsledků a doba dotazu. Trigram je volitelný kvůli velikosti, pod tři znaky použít omezený scan nebo vyžádat užší rozsah.

## Aktualizace a zotavení

1. Rozbal výběr skupin na jedinečné FeedId. Na feed rezervuj jeden pokus pod zámkem s obnovitelným lease. ETag, Last-Modified, velikost a čas změny jsou předfiltry. Kandidáty zkoušej podle priority, vykazuj použitý zdroj a důvod fallbacku.
2. Kopíruj do nového staging souboru. Lokální handle pokud možno blokuje zápis a přejmenování. Při slabších garancích ověř před/po identitu, délku, čas a druhým čtením hash. Neověřitelnou stabilitu na UNC odmítni. Pro HTTP ověř odpověď a očekávanou délku, hlídej timeout i během těla. Částečné přenosy zahoď. Pro ZIP vyber explicitní entry při nejednoznačnosti; streamuj do vlastního souboru, nikdy neextrahuj cesty z archivu. Limit vstupních i rozbalených bajtů, počtu položek, poměru a času. Vnořené archivy v první verzi odmítnout.
3. Zavři a flushni snapshot, validuj XML do EOF, spočítej hash skutečných XML bajtů včetně BOM, analyzuj profil. Přejmenuj ve stejném svazku do cache. Existující objekt téhož hashe ověř před znovupoužitím.
4. Porovnej kanonické cesty, četnost přítomnosti v rodičích a kardinalitu s historií. Nová volitelná cesta je informace, jednorázová absence dříve volitelné je variabilita. Změna URI, ztráta povinného klíče či přechod 1:N u jednohodnotového mapování vyžadují kontrolu. U malého vzorku označ závěr jako nejistý. Nekompatibilní mapování zadrží aktivaci.
5. Zapiš staging generaci v omezených transakčních dávkách. Během indexace pro všechny dotazy platí starý aktivní ukazatel. Sleduj velikost DB, WAL, staging, cache a volný prostor pro rollback i souběh dvou generací.
6. Jedna krátká transakce ověří existující snapshot, očekávanou starou generaci a revizi profilu, počty a stav. Nastaví aktivní ukazatel pod podmínkou původního ID, uloží historii struktury, úspěch a stav. Při konfliktu rollback a nový pokus. Zrušení před commitem znamená rollback, po commitu zaznamenat úspěch.
7. Výsledek nese FeedId, GenerationId, hash, revizi selektoru a ordinal. Čtenář si na dobu používání připne generaci i snapshot. Při expiraci nabídni obnovení dotazu. Při startu ověř manifesty, zámky a integritu; nedokončené kandidáty opusť a odstraň po dávkách. Uvolni pouze neaktivní generace bez lease, následně snapshot bez referencí. Kontroluj vlastnictví, skutečný kořen, reparse pointy a souběh nového držitele. Nikdy nečisti originál zdroje.

## Záloha a prostor

Databáze s WAL vyžaduje lokální souborový systém se sdílenou pamětí a zamykáním. Inicializace ověří vlastnosti poskytnutého kořene. Při nepodporovaném přesměrování oznámí problém; nesmí si vybrat náhradní cestu mimo modul. Omezení se týká databáze, zdrojový adaptér může číst vzdálený feed.

Serializace konfigurace i diagnostiky používá povolovací seznam vlastností. V importu zakázat přímé credential hodnoty, záhlaví Authorization/Cookie, URI s userinfo a URL s přístupovým podpisem. Citlivou část zdroje uložit odděleně přes secret reference. Do diagnostiky nevkládat zdrojové XML, hodnoty indexu, odpověď HTTP ani úplné URL. Cache XML a index mohou samy obsahovat osobní údaje; omezit přístup ACL účtu a umožnit řízené odstranění feedu včetně cache a historie.

Verzovaný JSON export konzistentně čte preference, skupiny, zdroje, plánování, mapování a kategorii; samostatně nabídnout zahrnutí strukturálních profilů a historie. Redigovat userinfo, query tokeny a hlavičky, přihlašovací údaje získat při obnově znovu. Záloha konfigurace sama neobnoví nedostupné XML. Pro plnou obnovu použít SQLite backup API a připnuté snapshoty s manifestem hashů; živý WAL nekopírovat jako samotný db soubor. Import do staging ověří schéma, limity, duplicity, reference, URI a konflikty ID před jedinou transakcí. Migrace používá user_version, zálohu, transakci a kontrolu FK; novější neznámé schéma otevřít pouze pro diagnostiku. Retence historie oddělená od cache. Výchozí politika při nedostatku prostoru zastaví nový pokus a zobrazí potřebné bajty, vždy chrání aktivní a připnuté generace. Kvóty, limity záloh a četnost checkpointů určí měření v D/E.
