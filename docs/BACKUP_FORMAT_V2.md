# Backup Format V2 — společná modernizace RH-050

Schválený architektonický směr · 9. 12. 2026 · SPB-V2-01: statický audit zdokumentován; implementace nezahájena. Vznik na základě [review Mastermindu](MASTERMIND_RH065_REVIEW.md) R2 a [schválených závěrů](MASTERMIND_RH065.md). Dokončené RH-050 zůstává uzavřené; toto je budoucí rozšíření, nikoli změna produkčního kódu.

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

## Cílová architektura — návrh k potvrzení v SPB-V2-02

Shell → ComponentRegistry → stávající JSON adaptéry a nové binární adaptéry → Backup Engine V2 → ověřený lokální kontejner → ověřená externí kopie. Restore Engine čte V1 i V2, validuje, připravuje neměnné lokální kandidáty a předává je transakčnímu koordinátoru. Příklady názvů a struktury níže nejsou zmrazeným API.

- Stávající JSON payloady přenášet beze změny jejich doménového významu; nejprve adaptér kompatibility, nikoli hromadná migrace všech modulů.
- Binární adaptér poskytuje explicitně povolené položky s logickou identitou, velikostí a konzistentním zdrojem streamu nebo snímkem. Manifest mapuje komponentu a verzi payloadu na položky a jejich SHA-256; žádné libovolné procházení datových adresářů.
- Dokumentový formát a verze payloadu jsou nezávislé. Rozpoznat formát podle obsahu, ne jen přípony. Starší/neznámou nebo nepodporovanou verzi bezpečně odmítnout nebo označit v přehledu podle stávajících pravidel; bez tichého vynechání při obnově.
- Lokální staging má vlastnictví, rozpočet, kontrolní součty, vazbu na konkrétní plán a explicitní životní cyklus. Znovu ověřit revizi zdroje, kandidátů a cíle před apply. Plánování nemění živá data; uvolnění plánu nesmí smazat aktivní recovery evidence.
- Při obnově binárních kolekcí navrhnout doménově konzistentní skupinové publikování a rollback, ne neřízenou extrakci ZIP přímo do živých dat. Před prvním zápisem ověřit ochranné kopie, volné místo na všech svazcích, oprávnění a validitu referencí. Při nejednoznačném stavu zachovat důkazy a blokovat nebezpečné zápisy.
- SQLite: konzistentní snímek přes podporovaný SQLite backup mechanismus a doménovou koordinaci tam, kde je úplný DB snapshot schválený; ne kopie aktivního .sqlite bez WAL. Při obnově kvalifikovat schéma, integritu a souběh s procesy. Rozsah dat určuje modul, ne obecný kontejner.
- Bezpečnost: striktní manifest, duplicitní a konfliktní názvy, traversal, absolutní cesty, reparse points, neplatná metadata, nepodporované komprese, počty položek, skutečně rozbalené bajty, rozpočet CPU/RAM/disku, zkrácené nebo poškozené soubory. Nepoužívat bezmyšlenkovitou extrakci všech položek. SHA-256 poskytuje integritu, nikoli autentizaci proti úmyslnému přepsání manifestu.
- Lokální automatická evidence: migrovat bezpečně s ochrannou kopií, rozlišit V1/V2 formát a velikost long, zachovat ID, čas, pinned a identitu; retence pouze pro prokazatelně vlastněné validní zálohy; žádné automatické mazání externích kopií. Rozpočet podle počtu i skutečné kapacity posoudit v SPB-V2-08, neměnit politiku bez schválení.
- Shell: výběr komponent, náhled obsahu a důsledků, průběh a rušení, kapacita a diagnostika, samostatný stav lokálního a externího cíle; zachovat TaskService a bezpečné ukončení. Inventarizovat všechny vstupní cesty (dialogy, automatika, obnova) v SPB-V2-02.

Ilustrativní struktura: manifest.json, configuration/, profiles/, modules/, databases/, assets/, attachments/. Fyzická hierarchie, přípona, přesné schéma, kompresní politika a algoritmus publikace se stanoví po prototypu; nevyžadovat konkrétní složky, pokud jednodušší manifest s bezpečnými logickými identifikátory postačí.

### Lokální a externí úložiště

Local First: vytvořit konzistentní lokální soubor, ověřit, publikovat bez přepsání, streamovaně přenést na externí cíl, ověřit vzdálenou kopii; evidovat výsledky odděleně. Výpadek NAS nezneplatní úspěšnou lokální zálohu. Obnova z externího zdroje přes ověřený lokální staging. Nevydávat síťový move za zaručeně atomický; řešit neurčitou publikaci bez nebezpečného automatického opakování. Stávající [RH-050 kvalifikace](RH-050_QUALIFICATION.md) doložila lokální NTFS a loopback SMB, nikoli skutečný vzdálený NAS. Kvalifikovat reálný SMB/UNC, přenosná úložiště, jejich limity (včetně FAT32), výpadek, plný disk a dostupnost po restartu; nepodporované či neověřené prostředí výslovně označit. Živé síťové DB, NAS serverová služba a synchronizace nejsou součástí tohoto návrhu.

### Kapacita a výkon — navržené testovací cíle, nikoli prokázané limity

| Scénář | Cíl prototypu |
|---|---:|
| Celková velikost zálohy | 100 GiB |
| Velká jednotlivá položka | 32 GiB |
| Počet položek | 100 000 |
| Dodatečná RAM kontejnerového enginu | 256 MiB |

Všechny velikosti a průběh používat jako 64bitové hodnoty. Oddělit velikost archivu, skutečně rozbalená data, metadata/index, staging, obnovovací kopie a paměť doménových adaptérů. Změřit špičku RAM proti definované základně, průchodnost, CPU, čas verifikace a obnovy. Prototyp nejprve s menšími syntetickými daty; testy velkého objemu pouze v kvalifikační etapě s dostatečnou kapacitou a souhlasem dle AGENTS.md. Zahrnout komprimovatelná i již komprimovaná data, mnoho malých souborů, ZIP64 hranice a zrušení. Žádné neomezené přijetí vstupu ani slíbené gigabajtové schopnosti před měřením.

## Revidovaný implementační plán

Pracovní označení SPB-V2. Náročnost orientační 8/10 celkem, nikoli časový odhad. Každý blok má vlastní schválené zadání, cílené ověření, stav předání a review podle rizika. První dva bloky jsou rozhodovací; produkční kód až po schválení výsledku prototypu.

| Blok | Obsah | Odhad | Předávací kritérium |
|---|---|---:|---|
| SPB-V2-01 | Statický audit Backup/Restore/Storage/Integration a RHA | 5/10 | Nálezy, hranice, rizika a plán; tento dokument |
| SPB-V2-02 | Specifikace a prototyp ZIP64, bezpečnost, limity, inventář konzumentů | 7/10 | Reprodukovatelný prototyp a GO/NO-GO backendu, schválené kontrakty a rozpočty |
| SPB-V2-03 | Streamovaný kontejnerový engine | 7/10 | Round-trip, integrity, bezpečná publikace, cancel, poškozený kontejner odmítnut |
| SPB-V2-04 | Rozšířené kontrakty komponent a adaptérů | 7/10 | JSON kompatibilita, binární testovací adaptér, konzistentní snapshot a vlastnictví |
| SPB-V2-05 | Čtečka V1 a integrace existujících JSON adaptérů | 6/10 | Staré zálohy a dosavadní payloady zachovány, V2 JSON round-trip, regresní testy |
| SPB-V2-06 | Streamované plánování obnovy a staging | 8/10 | Neměnný kandidát, ověřený plán, kapacita, bez živých zápisů, ochrana proti změně |
| SPB-V2-07 | Transakční obnova binárních dat a rollback | 9/10 | Fault injection, obnovení po pádu, Merge/Replace, žádná ztráta původních dat, nezávislé review |
| SPB-V2-08 | Automatika, migrace evidence a retence | 7/10 | Smíšená V1/V2 evidence, pinned, souběh, cizí soubory nedotčeny |
| SPB-V2-09 | Databázové snímky a kvalifikace binárních adaptérů | 8/10 | Reálný konzument nebo reprezentativní testovací DB + soubory; konzistence WAL, integrita a rollback |
| SPB-V2-10 | Shell, nastavení, průběh a diagnostika | 5/10 | Funkční workflow v obou motivech, cancel, chyby a vizuální kvalifikace |
| SPB-V2-11 | NAS, přenosná úložiště, výkon a zátěž | 8/10 | Doložená matice prostředí, kapacitní a výkonnostní výsledky, výpadky, explicitní hranice podpory |
| SPB-V2-12 | Nezávislé review, regrese, dokumentace a vydání | 6/10 | Uzavření nálezů, finální regrese dle AGENTS.md, schválený release a merge |

Závislosti: 02 před 03–04; 03–04 před 05; 05–06 před 07; 07 před produkční binární obnovou a 09; 08 využívá ověřenou publikaci z 03–05; 10 po ověření potřebných kontraktů; 11–12 nad integrovaným kandidátem. Zachovat průběžně funkční V1; žádný přechod výchozího zápisu na V2 dříve, než je kvalifikována odpovídající obnova. Před finálním vydáním relevantní regresní testy všech dotčených modulů, ne automaticky celá sada po každém dílčím bloku.

Doporučené pořadí prací: dokončit Prism, následně Calendar RH-077, poté SPB-V2 před produkční integrací nových datově náročných modulů. Toto je doporučení plánování, nikoli automatická změna schválených priorit ADX, System Tray, Scribe nebo dalších kapitol. Termín, případné RH-ID a zahájení produkční implementace schválit samostatně.

## Otevřené technické body

Statický audit dokončen v SPB-V2-01 v uvedeném rozsahu. K rozhodnutí zůstává vztah k RH-064 (RHA) podle doporučení výše, kvalifikace backendu a volba jediného vhodného kontejnerového řešení; přípona, přesné schéma, algoritmus integrity, limity, komprese, retence, kvalifikace úložišť, bezpečné čtení ZIP (cesty, duplicity, dekomprese, velikost), kompatibilita V1/V2, ochrana citlivých dat, selhání nebo přerušení obnovy, chování při souběhu. Šifrování není tímto schválením nově rozhodnuto. Konkrétní rozsah Archivistu a Cookbooku odvodit z jejich budoucích datových kontraktů; neukládat soukromé katalogy do Gitu.

## Akceptace a stav předání

Po samostatném schválení implementace prokázat round-trip velkých binárních položek bez nepřiměřené alokace, kompatibilitu V1, selektivní obnovu, zachování dat při chybě a konfliktu, odmítnutí poškozených či škodlivých kontejnerů, relevantní regresní testy všech skutečně dotčených modulů. Limity a síťové chování doložit měřením. Kompletní produkční integrace Mastermindu závisí na kvalifikovaném zálohování jeho binárních dat.

**Stav předání SPB-V2-01:** statický audit a revidovaný plán zdokumentovány; ověřeny uvedené zdrojové kontrakty a limity na main. Neproveden build, automatické testy, prototyp ani benchmark; žádný nový výsledek testů se netvrdí. Nebyl ověřen místní pracovní strom, kompletní inventář konzumentů ani rozpracovaná větev Prismu; dosavadní známé dluhy RH-050 zůstávají. Produkční kód, verze a existující zálohy nezměněny. Další krok po samostatném schválení: SPB-V2-02, nejprve zkontrolovat aktuální repozitář a skutečné rozdíly, připravit specifikaci a omezený reprodukovatelný prototyp; žádné automatické zahájení, vydání nebo merge. Priorita a případné nové RH-ID zůstávají k samostatnému rozhodnutí.
