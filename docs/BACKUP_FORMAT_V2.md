# Backup Format V2 — společná modernizace RH-050

**Aktuální stav:** Backup V2 je vydaný od 13. 12. 2026 a od 14. 12. 2026 je jediným systémem záloh ([ACTIVATE-RELEASE](BACKUP_FORMAT_V2_ACTIVATE_RELEASE.md), [CLEANUP](SPB_V2_CLEANUP.md)). Následuje původní specifikace z 9. 12. 2026.

Schválený architektonický směr · 9. 12. 2026 · SPB-V2-01: statický audit a nezávislé review uzavřeny; implementace nezahájena. Vznik na základě [review Mastermindu](MASTERMIND_RH065_REVIEW.md) R2 a [schválených závěrů](MASTERMIND_RH065.md). Dokončené RH-050 zůstává uzavřené; toto je budoucí rozšíření, nikoli změna produkčního kódu.

## Důvod

V aktuálním `src/RadimHub.Backup/BackupFormat.cs` ověřeny `PayloadBytes = 32 * 1024 * 1024`, `DocumentBytes = 64 * 1024 * 1024`, `JsonDepth = 48`. JSON formát není vhodný pro rozsáhlé binární prostředky. Potřeba se týká Mastermindu (.mmind s přílohami) a potenciálně Archivistu a Cookbooku (obrazová data a databáze). Neřešit pouhým zvýšením limitů nebo tichým vynecháním příloh.

## Schválený směr

- Standardní ZIP kontejner s verzovaným UTF-8 JSON manifestem a binárními položkami.
- Streamované vytváření a obnova, omezené využití paměti, kontrolní součty a validace manifestu, obsahu i referencí.
- Selektivní obnova modulů; zachovat existující Merge/Replace, ochranné kopie, transakční protokol a doménovou validaci.
- Čtení stávajících JSON záloh V1 bez ztráty jejich významu; samostatná výměna JSON dat zůstává možná.
- Připravenost pro NAS/přenosná úložiště po kvalifikaci skutečných záruk zápisu a zotavení.
- Mastermind: úplná záloha interních dokumentů, potřebných prostředků, knihovních metadat, vlastních šablon a stylů; pravidla externích odkazů, archivu a koše konkretizovat. Nezálohovat automaticky cache, dočasná data a libovolné externí soubory.

## SPB-V2-01 — audit a zpřesnění (9. 12. 2026)

Referenční stav: main, commit `33965961ee9e45c72d6590b3f55005cad2733dbc`. Statická kontrola hlavních zdrojů Backup, Restore, Storage, Integration, vybraných adaptérů Image Converter a XML Feed Explorer, ShellBackupScheduler, testovacího kódu a dokumentace RH-050/RHA. Nejde o nový build, měření, kompletní audit všech konzumentů ani audit rozpracované větve Prismu. Před implementací zkontrolovat změny od referenčního commitu, zvláště po integraci Prismu a Calendaru.

### Nálezy a dopady

| ID | Zdroj (pod src/) | Ověřený stav | Dopad / priorita |
|---|---|---|---|
| BV2-01 | [BackupFormat.cs](../src/RadimHub.Backup/BackupFormat.cs) | 64 MiB dokument, 32 MiB payload, 64 komponent, JSON depth 48; Encode serializuje tělo a obálku do byte[] | Vysoká: zachovat omezení čtečky V1, zavést oddělené rozpočty V2 |
| BV2-02 | [BackupEngine.cs](../src/RadimHub.Backup/BackupEngine.cs) | CaptureAsync shromažďuje JSON payloady, vrací byte[] a BackupDocument; PublishCopy znovu čte celé bajty | Kritická: streamovaný capture, validace, kopie a publikace |
| BV2-03 | [BackupFiles.cs](../src/RadimHub.Backup/BackupFiles.cs) | Read alokuje pole velikosti souboru; PublishNew pracuje s byte[], flush, SHA-256, move bez přepsání a následná verifikace | Kritická: streamování při zachování bezpečné publikace |
| BV2-04 | [BackupRegistry.cs](../src/RadimHub.Backup/BackupRegistry.cs) | BackupAdapter.Create<T> projektuje allowlist DTO na JsonElement, registrace ID a verze payloadu | Kritická: přidat opt-in binární prostředky a jejich reference, nezahodit existující validátory |
| BV2-05 | [AutomaticBackups.cs](../src/RadimHub.Backup/AutomaticBackups.cs) | Pevná .json cesta, evidence verze 1, int Size, horní limit V1, lokální lock, připnutí a retence dle identity | Vysoká: verzovaná migrace evidence, smíšená retence V1/V2, 64bitové velikosti |
| BV2-06 | [LocalBackupFile.cs](../src/RadimHub.Backup/LocalBackupFile.cs) | CheckAndMaybeDelete používá int size, ověřuje identitu, hash a skutečnou cestu pod otevřeným handle | Vysoká: long size, zachovat ochrany před smazáním cizího souboru |
| BV2-07 | [RestorePlanner.cs](../src/RadimHub.Restore/RestorePlanner.cs) | Preview(ReadOnlyMemory<byte>) vytváří kopii celé zálohy, váže hash zálohy, kandidátů, revizí a voleb na potvrzení | Kritická: ověřený zdroj a diskové kandidáty bez kopie celé zálohy v RAM, zachovat vazbu potvrzení |
| BV2-08 | [RestoreTarget.cs](../src/RadimHub.Restore/RestoreTarget.cs) | TargetPreview.Candidate je byte[], preflight a apply používají ReadOnlyMemory<byte> | Kritická: nový kontrakt pro velké kandidáty, nesnižovat garance revizí a koordinace |
| BV2-09 | [ComponentRestorePlan.cs](../src/RadimHub.Restore/ComponentRestorePlan.cs) | Projekce kandidátů jsou ImmutableArray<byte>, společné plánování a validace komponenty | Kritická: neměnný souborový kandidát s integritou a životním cyklem |
| BV2-10 | [VerifiedRecoveryCopy.cs](../src/RadimHub.Restore/VerifiedRecoveryCopy.cs) | Hash streamuje, ReadAllBytes alokuje pole s checked(int) | Vysoká: bezpečný streamový přístup k ověřeným ochranným kopiím |
| BV2-11 | [DocumentFile.cs](../src/RadimHub.Storage/DocumentFile.cs) | ReadAllBytes, revize SHA-256, write-lock, flush, kontrola revize před move | Vysoká: malé dokumenty ponechat; doplnit souborovou publikaci pro velká data, nikoli plošný přepis Storage |
| BV2-12 | [ComponentRegistry.cs](../src/RadimHub.Integration/ComponentRegistry.cs) | Jeden BackupAdapter na komponentu, registrované cíle a komponentové plánovače nezávislé na editoru | Vysoká: kompatibilní rozšíření registrace, žádná závislost na otevřeném modulu |

Další ověřené vazby: [RestoreCoordinator](../src/RadimHub.Restore/RestoreCoordinator.cs) již připravuje ochranné kopie, ověřuje kapacitu a důkazy před zápisem, vede stav obnovy a rollback; [RestoreCapacity](../src/RadimHub.Restore/RestoreCapacity.cs) používá long pro nároky, ale kandidáty přijímá v paměti; [RestoreJournal](../src/RadimHub.Restore/RestoreJournal.cs) eviduje stavy a hashe ochranných kopií, max. 128 cílů. Nepovažovat každý soubor sbírky za samostatný cíl žurnálu bez ověření škálování. [RestoreGate](../src/RadimHub.Restore/RestoreGate.cs) a [RecoveryLifecycle](../src/RadimHub.Integration/RecoveryLifecycle.cs) koordinují obnovu a zapisovatele; brána sama nezaručuje jeden globální časový snapshot všech modulů. [XmlFeedExplorerBackup](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs) již pořizuje doménový konfigurační snapshot katalogu; nenahrazovat jej automaticky kopírováním celé SQLite DB. [ImageConverterTransfer](../src/Modules/ImageConverter/ImageConverter.Module/ImageConverterTransfer.cs) na main používá JSON adaptér; znovu posoudit po sloučení Prismu.

### Co zachovat

RestoreGate, RestoreCoordinator a transakční žurnál (případné verzování po auditu), ochranné kopie, kontrolu kapacity, Merge/Replace, konflikty, přemapování ID a cest, validaci domén, bezpečnou publikaci bez přepsání cizího souboru, retenci a připínání, SHA-256, profily a nezávislou registraci poskytovatelů. Nepovolovat tichou ztrátu dat. Zachovat stávající ochrany proti souběžným změnám, ne pouze jejich názvy.

### Vztah k Archive Tool a RHA — doporučení auditu

[ARCHIVE_TOOL_LITE.md](ARCHIVE_TOOL_LITE.md) § 11 popisuje RH-049 jako odložený experiment s vlastním kontejnerem, adaptivní kompresí, případným šifrováním/zotavením a samostatnou čtečkou. RH-064 předpokládá systémové zálohy RHA. Backup V2 nemá čekat na RH-049: preferovat běžný ZIP/ZIP64 a dokumentovaný manifest, kandidát System.IO.Compression (bez nové nativní závislosti), podmíněno praktickou kvalifikací. RH-048 a RH-049 ponechat; RH-064 doporučeno revidovat ve prospěch V2, ale dosavadní RH-ID a stav neměnit bez samostatného rozhodnutí. Žádné nové proprietární kodeky, šifrování ani obecný archivační modul v rozsahu SPB-V2.

### Vztah k Singularity (RH-048) — schválený architektonický směr 9. 12. 2026

Backup V2 a Singularity (Archive Tool Lite) mají technologický překryv, nikoli vzájemnou funkční závislost. Backup V2 je samostatná systémová služba a nesmí vyžadovat otevřený ani implementovaný modul Singularity. Singularity je obecný uživatelský nástroj pro správu archivů; nesmí obcházet doménové validace a transakční obnovu Backup/Restore.

- V SPB-V2-02 posoudit opakovaně použitelné nízkoúrovňové schopnosti: ZIP/ZIP64, streamované I/O, kompresní volby po položkách, omezené čtení metadat a rozbalených bajtů, kontrolu integrity, bezpečnost názvů/cest a rušení operací. Zohlednit požadavky [ARCHIVE_TOOL_LITE.md](ARCHIVE_TOOL_LITE.md), zejména § 4, § 7 a AT-A.
- V SPB-V2 implementovat pouze skutečně potřebné schopnosti Backup V2 a udržet je oddělené od manifestu záloh, registrace komponent, retence a transakční obnovy. Neslibovat univerzální extrakci ani podporu dalších formátů jen kvůli budoucímu Singularity.
- Budoucí AT-A ověří reuse podle skutečného kódu a kvalifikačních důkazů. Pokud bude společný konzument doložen, vyčlenit vhodné části do jediné UI-nezávislé knihovny. Pracovní název RadimHub.Archiving je pouze kandidát; stávající návrh RadimHub.ArchiveProcessing posoudit jako možného vlastníka společné vrstvy, nevytvářet dvě překrývající se knihovny. Konečné názvy, hranice, API, závislosti a případnou extrakci schválit po auditu.
- Sdílet pouze kompatibilní mechanismy, nikoli automaticky bezpečnostní politiku. Backup V2 pracuje s vlastní striktní obálkou a deklarovanými položkami; Singularity přijímá cizí archivy a vyžaduje samostatnou kvalifikaci formátů, cest, extrakce, kolizí a publikace. CRC a SHA-256 mají rozdílné role; formátové ověření nenahrazuje integritu manifestu ani doménová pravidla obnovy.
- Převzít výsledky testů jen při doložené nezměněnosti relevantního kódu, závislostí a podmínek podle AGENTS.md; nové použití a změny kontraktů kvalifikovat u skutečně dotčených konzumentů.
- RHA (RH-049) zůstává odložený experiment, RH-064 k samostatné revizi. Žádné nové RH-ID, změna pořadí, rozšíření formátů nebo produkční implementace tímto rozhodnutím.

## Vyhodnocení nezávislého review — schváleno 9. 12. 2026

Zdroj: [BACKUP_FORMAT_V2_REVIEW.md](BACKUP_FORMAT_V2_REVIEW.md), posuzovaný stav `93357af`. Claude namátkově ověřil audit, nikoli všechny nálezy nezávisle. Uživatel schválil následující společné vyhodnocení. Původní review zůstává historickým podkladem.

| ID | Schválené rozhodnutí |
|---|---|
| B1 | Přijato: položka binární zálohy je celý neprůhledný soubor deklarovaný komponentou, s logickým ID, velikostí a SHA-256; žádný obecný framework binárních kolekcí bez konzumenta. |
| B2 | Přijato upraveně: výměna složky na stejném svazku je preferovaná strategie vhodných kolekcí, nikoli univerzální mechanismus. Dvě přejmenování nejsou jedna atomická transakce; zachovat žurnál, ochrannou kopii a zotavení každého mezistavu. |
| B3 | Přijato: zálohovat poslední konzistentní publikované dokumenty, ne autosave žurnály; přehled výslovně upozorní na nezahrnuté neuložené změny. |
| B4 | Přijato: konfigurační, kompletní a vlastní zálohy s transparentním rozsahem; podrobnosti automatických plánů rozhodnout v SPB-V2-02. Deduplikace napříč zálohami není v základním rozsahu. |
| B5 | Přijato: první kvalifikace prototypu 10 GiB, jednotlivá položka nad 4 GiB, 10 000 položek, 256 MiB dodatečné RAM enginu; nejde o konečné produktové limity. |
| B6 | Přijato částečně: formát umožní celý konzistentní databázový snímek jako soubor; konkrétní SQLite adaptér a jeho kvalifikace až s prvním skutečným konzumentem. |
| B7 | Přijato: kompresní politika podle typu položky, ověřit měřením. |
| B8 | Přijato upraveně: vývoj Mastermindu může běžet bez V2; úplná produkční integrace vyžaduje kvalifikovaný Backup V2. Zachovat schválenou skutečnou knihovnu dokumentů, nikoli pouhý pohled na složky. |

Zachovat jednoduchou implementaci, škálovatelnou architekturu a ochranu dat. Osm bloků nahrazuje předchozí dvanáctiblokový návrh (historie v Gitu). Náročnosti jsou orientační, nelze je sčítat jako časové odhady. Schválení neznamená zahájení prototypu nebo produkční implementace.

## Cílová architektura — schválené principy, kontrakty k potvrzení v SPB-V2-02

Shell → ComponentRegistry → stávající JSON adaptéry a nové binární adaptéry → Backup Engine V2 → ověřený lokální kontejner → ověřená externí kopie. Restore Engine čte V1 i V2, validuje, připravuje neměnné lokální kandidáty a předává je transakčnímu koordinátoru. Příklady názvů a struktury níže nejsou zmrazeným API.

- Stávající JSON payloady přenášet beze změny jejich doménového významu; nejprve adaptér kompatibility, nikoli hromadná migrace všech modulů.
- Binární adaptér deklaruje explicitně povolené celé soubory s logickou identitou, 64bitovou velikostí a konzistentním zdrojem čtení. Manifest mapuje komponentu a verzi payloadu na položky a jejich SHA-256; kontejnerový engine neinterpretuje obsah .mmind ani jiných doménových souborů. Validace přísluší modulu. Žádné libovolné procházení datových adresářů ani spekulativní obecný framework kolekcí.
- Dokumentový formát a verze payloadu jsou nezávislé. Rozpoznat formát podle obsahu, ne jen přípony. Starší/neznámou nebo nepodporovanou verzi bezpečně odmítnout nebo označit v přehledu podle stávajících pravidel; bez tichého vynechání při obnově.
- Lokální staging má vlastnictví, rozpočet, kontrolní součty, vazbu na konkrétní plán a explicitní životní cyklus. Znovu ověřit revizi zdroje, kandidátů a cíle před apply. Plánování nemění živá data; uvolnění plánu nesmí smazat aktivní recovery evidence.
- Pro vhodné spravované kolekce preferovat přípravu kompletního kandidáta (Merge/Replace) ve stagingu na stejném svazku jako živá složka, doménovou validaci a řízenou výměnu složek pod RestoreGate. Kolekce může být jeden logický cíl žurnálu, nikoli jeden cíl na soubor. Před prvním zápisem ověřit ochranné kopie, kapacitu všech svazků, oprávnění, reference a revize. Přejmenování původní složky na ochrannou kopii a kandidáta na živou složku jsou dvě samostatné operace: žurnál eviduje záměr a ověřené dokončení každé, zotavení musí pokrýt pád mezi nimi i rollback. Kvalifikovat otevřené handle, změny mimo aplikaci, identitu/cesty a všechny mezistavy; při neurčitém stavu zachovat důkazy a blokovat zápisy. Nepředpokládat univerzální atomičnost ani stejné záruky na NAS. Pro nevhodné cíle ponechat doménový obnovovací mechanismus; žádná přímá extrakce do živých dat.
- SQLite: formát přijme hotový konzistentní databázový snímek jako celý soubor bez změny kontejneru. Implementaci konkrétního SQLite adaptéru odložit do vzniku prvního konzumenta s požadavkem na úplnou DB zálohu; použít podporovaný SQLite backup mechanismus a doménovou koordinaci, nikoli kopii aktivní .sqlite bez WAL. Schéma, integritu, souběh a rollback kvalifikovat s tímto konzumentem. XML Feed Exploreru neměnit stávající doménový rozsah jen kvůli V2.
- Bezpečnost: striktní manifest, duplicitní a konfliktní názvy, traversal, absolutní cesty, reparse points, neplatná metadata, nepodporované komprese, počty položek, skutečně rozbalené bajty, rozpočet CPU/RAM/disku, zkrácené nebo poškozené soubory. Nepoužívat bezmyšlenkovitou extrakci všech položek. SHA-256 poskytuje integritu, nikoli autentizaci proti úmyslnému přepsání manifestu.
- Lokální automatická evidence: migrovat bezpečně s ochrannou kopií, rozlišit V1/V2 formát a velikost long, zachovat ID, čas, pinned a identitu; retence pouze pro prokazatelně vlastněné validní zálohy; žádné automatické mazání externích kopií. Rozpočet podle počtu i skutečné kapacity a pravidla automatických plánů rozhodnout v SPB-V2-02, implementovat v SPB-V2-06; neměnit retenci bez schválení.
- Shell: výběr komponent, náhled obsahu a důsledků, průběh a rušení, kapacita a diagnostika, samostatný stav lokálního a externího cíle; zachovat TaskService a bezpečné ukončení. Inventarizovat všechny vstupní cesty (dialogy, automatika, obnova) v SPB-V2-02.

Ilustrativní struktura: manifest.json, configuration/, profiles/, modules/, databases/, assets/, attachments/. Fyzická hierarchie, přípona, přesné schéma, kompresní politika a algoritmus publikace se stanoví po prototypu; nevyžadovat konkrétní složky, pokud jednodušší manifest s bezpečnými logickými identifikátory postačí.

### Rozsah záloh a otevřené dokumenty

| Režim | Obsah | Příklad frekvence (nikoli výchozí nastavení) |
|---|---|---|
| Konfigurační | Nastavení, profily a deklarovaná malá strukturovaná data | Denně |
| Kompletní | Veškerá deklarovaná data vybraných modulů, včetně binárních souborů | Týdně či měsíčně |
| Vlastní | Výběr modulů a podporovaných kategorií dat | Ručně nebo dle vlastního plánu |

Přesné kategorie, výchozí volby, frekvence, počet souběžných plánů, retence a kapacitní rozpočty konkretizovat v SPB-V2-02. Přehled zálohy musí uvádět, co je a není zahrnuto; nikdy neoznačit konfigurační zálohu za úplnou. Záloha otevřených dokumentů zachycuje poslední konzistentní publikovaný stav, nezahrnuje neuložené změny ani zotavovací autosave žurnály. Ověřit stabilitu souboru při čtení vůči souběžné publikaci (revize, bezpečný handle/snapshot, případně omezené opakování); vazby mezi soubory a metadaty musí zůstat konzistentní. Nezaručit globální bod v čase, pokud jej adaptér neposkytuje. Neuložené změny při obnově řešit stávající koordinací editorů, ne tiše zahodit.

### Kompresní politika

Výchozí směr: komprimovat JSON, XML, CSV a text; již komprimované JPEG, PNG, WebP, .mmind, ZIP a 7Z ukládat bez další komprese. Databázové snímky podle měření až s konzumentem. Kvalifikovat skutečné chování backendu, nikoli spoléhat na příponu jako bezpečnostní kontrolu. System.IO.Compression zůstává hlavním kandidátem; případný alternativní backend posoudit v prototypu (review uvádí SharpZipLib již v XmlFeeds; ověřit aktuální závislost a licenci). Neimplementovat deduplikaci napříč zálohami ani vlastní kompresní algoritmus v základním rozsahu.

### Lokální a externí úložiště

Local First: vytvořit konzistentní lokální soubor, ověřit, publikovat bez přepsání, streamovaně přenést na externí cíl, ověřit vzdálenou kopii; evidovat výsledky odděleně. Výpadek NAS nezneplatní úspěšnou lokální zálohu. Obnova z externího zdroje přes ověřený lokální staging. Nevydávat síťový move za zaručeně atomický; řešit neurčitou publikaci bez nebezpečného automatického opakování. Stávající [RH-050 kvalifikace](RH-050_QUALIFICATION.md) doložila lokální NTFS a loopback SMB, nikoli skutečný vzdálený NAS. Kvalifikovat reálný SMB/UNC, přenosná úložiště, jejich limity (včetně FAT32), výpadek, plný disk a dostupnost po restartu; nepodporované či neověřené prostředí výslovně označit. Živé síťové DB, NAS serverová služba a synchronizace nejsou součástí tohoto návrhu.

### Kapacita a výkon — navržené testovací cíle, nikoli prokázané limity

| Scénář | Cíl prototypu |
|---|---:|
| Celková velikost zálohy | 10 GiB |
| Velká jednotlivá položka | Nad 4 GiB (ověření ZIP64) |
| Počet položek | 10 000 |
| Dodatečná RAM kontejnerového enginu | 256 MiB |

Všechny velikosti a průběh používat jako 64bitové hodnoty. Oddělit velikost archivu, skutečně rozbalená data, metadata/index, staging, obnovovací kopie a paměť doménových adaptérů. Změřit špičku RAM proti definované základně, průchodnost, CPU, čas verifikace a obnovy. Prototyp nejprve s menšími syntetickými daty, poté cíle tabulky v omezeném rozsahu s dostatečnou kapacitou a souhlasem dle AGENTS.md. Původní cíle 100 GiB / 32 GiB / 100 000 položek nejsou povinnou kvalifikací první verze; větší scénáře v SPB-V2-08 či později pouze s doloženou potřebou konzumenta. Menší testovací cíle nejsou důvodem k zavedení zbytečných trvalých limitů. Zahrnout komprimovatelná i již komprimovaná data, mnoho malých souborů, ZIP64 hranice a zrušení. Žádné neomezené přijetí vstupu ani slíbené gigabajtové schopnosti před měřením.

## Revidovaný implementační plán — osm bloků

Pracovní označení SPB-V2. Celková orientační náročnost 8/10 (významná modernizace), nikoli časový odhad. Rozsah byl zúžen po review, čísla upřesnit po prototypu. Každý blok má vlastní schválené zadání, cílené ověření, stav předání a review podle rizika. První dva bloky jsou rozhodovací; produkční kód až po schválení výsledku prototypu.

| Blok | Obsah | Odhad | Předávací kritérium |
|---|---|---:|---|
| SPB-V2-01 | Statický audit a nezávislé review | Uzavřeno | Nálezy, rizika, schválené závěry B1–B8 a tento plán |
| SPB-V2-02 | Specifikace a prototyp ZIP64, bezpečnost, limity, inventář konzumentů, režimy záloh a hranice reuse pro Singularity | 7/10 | Reprodukovatelný prototyp, GO/NO-GO backendu, schválené kontrakty, rozpočty a politika automatických záloh |
| SPB-V2-03 | Streamovaný kontejnerový engine, čtečka V1 a kompatibilita JSON adaptérů | 7/10 | V1 a V2 round-trip, integrita, bezpečná publikace, cancel, poškozený kontejner odmítnut, dosavadní payloady zachovány |
| SPB-V2-04 | Souborové binární adaptéry a streamované plánování obnovy | 8/10 | Reprezentativní adaptér, konzistentní zdroje, neměnný diskový kandidát, ověřený plán, kapacita, bez živých zápisů |
| SPB-V2-05 | Transakční obnova, staging, vhodná výměna složek a rollback | 9/10 | Fault injection včetně každého mezistavu, zotavení po pádu, Merge/Replace, ochrana původních dat, nezávislé review |
| SPB-V2-06 | Automatické zálohy, migrace evidence a retence | 7/10 | Režimy záloh podle schválené politiky, smíšená V1/V2 evidence, 64bitové velikosti, pinned, souběh, cizí soubory nedotčeny |
| SPB-V2-07 | Integrace Shellu, nastavení, průběh a diagnostika | 5/10 | Transparentní rozsah záloh, workflow, cancel, chyby a vizuální kvalifikace obou motivů |
| SPB-V2-08 | Kvalifikace NAS, přenosných úložišť, výkonu, review, regrese a vydání | 8/10 | Matice prostředí, výpadky, kapacitní výsledky, uzavření nálezů, finální regrese dle AGENTS.md, schválený release a merge |

Závislosti: 02 před 03–04; 03 před kvalifikací obnovy V2, 04 před 05; 05 před produkční binární obnovou; 06 používá ověřenou publikaci a politiku z 02–03; 07 po potřebných kontraktech; 08 nad integrovaným kandidátem. Zachovat průběžně funkční V1; nepřepnout výchozí zápis na V2 před kvalifikací odpovídající obnovy. Před finálním vydáním relevantní regresní testy všech dotčených modulů dle AGENTS.md.

Odloženo do vzniku konkrétního konzumenta: úplné SQLite adaptéry, další obecné mechanismy binárních kolekcí, deduplikace napříč zálohami a kvalifikace vyšších kapacit. Neodkládat bezpečné základní souborové kontrakty ani kompatibilitu V1. Vývoj Mastermindu může běžet nezávisle, produkční integrace celého schváleného rozsahu vyžaduje kvalifikované úplné zálohování.

Doporučené pořadí prací: dokončit Prism, následně Calendar RH-077, poté SPB-V2 před produkční integrací nových datově náročných modulů. Toto je doporučení plánování, nikoli automatická změna schválených priorit ADX, System Tray, Scribe nebo dalších kapitol. Termín, případné RH-ID a zahájení produkční implementace schválit samostatně.

## Požadavky z Calendaru RH-077 (CAL-R07 a CAL-R09)

Evidované při review Calendaru RH-077 (CAL-S2, rozhodnutí D2 z 9. 12. 2026) jako požadavky k posouzení v Backup V2. Dnešní architektura zálohování a společný Restore engine se kvůli nim nemění ([CALENDAR_RH077.md](CALENDAR_RH077.md), kapitoly 1 a 13.1).

- **CAL-R07 – strukturovaná upozornění při zálohování:** komponenta musí umět předat neúplný export (například nečitelné preference Calendaru, dnes stav `unreadable` v payloadu) jako strukturované upozornění, které uvidí výsledek zálohy i náhled obnovy, ne jen text v payloadu.
- **CAL-R09 – volitelné cíle obnovy (k posouzení):**
  - rozlišit kritická data (například poznámky) a méně důležité preference (například rozložení plochy);
  - umožnit výslovně vynechat nepřístupný volitelný cíl před potvrzením obnovy, nikdy ne automaticky;
  - transparentní náhled i výsledek obnovy s uvedením vynechaných cílů;
  - zachovat revize, transakční garance, ochranné kopie a rollback;
  - žádné automatické přeskakování libovolných chyb.

  Do té doby platí přijaté bezpečné odmítnutí: když nelze přečíst ani ověřit `workspace.json`, obnova Calendaru se odmítne a nic se nezapíše.

## Otevřené technické body

Statický audit dokončen v SPB-V2-01 v uvedeném rozsahu. K rozhodnutí zůstává vztah k RH-064 (RHA) podle doporučení výše, kvalifikace backendu a volba jediného vhodného kontejnerového řešení; přípona, přesné schéma, algoritmus integrity, limity, komprese, retence, kvalifikace úložišť, bezpečné čtení ZIP (cesty, duplicity, dekomprese, velikost), kompatibilita V1/V2, ochrana citlivých dat, selhání nebo přerušení obnovy, chování při souběhu. Šifrování není tímto schválením nově rozhodnuto. Konkrétní rozsah Archivistu a Cookbooku odvodit z jejich budoucích datových kontraktů; neukládat soukromé katalogy do Gitu.

## Akceptace a stav předání

Po samostatném schválení implementace prokázat round-trip velkých binárních položek bez nepřiměřené alokace, kompatibilitu V1, selektivní obnovu, zachování dat při chybě a konfliktu, odmítnutí poškozených či škodlivých kontejnerů, relevantní regresní testy všech skutečně dotčených modulů. Limity a síťové chování doložit měřením. Kompletní produkční integrace Mastermindu závisí na kvalifikovaném zálohování jeho binárních dat.

**Stav předání SPB-V2-01:** statický audit a nezávislé review uzavřeny, schválené závěry B1–B8 zapracovány, osmiblokový plán zdokumentován; schválena technologická návaznost na Singularity RH-048 bez vzájemné závislosti; ověřeny uvedené zdrojové kontrakty a limity na main. Neproveden build, automatické testy, prototyp ani benchmark; žádný nový výsledek testů se netvrdí. Nebyl ověřen místní pracovní strom, kompletní inventář konzumentů ani rozpracovaná větev Prismu; dosavadní známé dluhy RH-050 zůstávají. Produkční kód, verze a existující zálohy nezměněny. Další krok po samostatném schválení: SPB-V2-02, nejprve zkontrolovat aktuální repozitář a skutečné rozdíly, připravit specifikaci a omezený reprodukovatelný prototyp; žádné automatické zahájení, vydání nebo merge. Priorita a případné nové RH-ID zůstávají k samostatnému rozhodnutí.
