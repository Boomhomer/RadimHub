# RadimHub – Settings, Profiles & Backup (RH-050)

## Schválené zadání

### 1. Kontext a pravidla

Pracujeme na větvi `feature/settings-profiles-backup`, založené z aktuálního main.

Prostuduj `AGENTS.md`, `docs/ROADMAP.md`, `docs/ARCHITECTURE.md`, `docs/DATA_STORAGE.md` a relevantní dokumentaci jednotlivých modulů.

Claude má pozastavenou práci na XML Feed Exploreru v samostatné pracovní větvi. Do této větve ani jejího rozpracovaného kódu nezasahuj. Existující stash ponech nedotčený.

Dodržuj pravidla střídavého vývoje agentů.

### 2. Cíl etapy

Vytvořit společnou infrastrukturu RadimHubu pro:

- Správu nastavení.
- Pracovní profily jednotlivých modulů.
- Globální a selektivní zálohování.
- Bezpečné obnovení a slučování dat.
- Přenos konfigurace mezi počítači.
- Jednoduchou integraci budoucích modulů.

Nejde o nový samostatný modul, ale o infrastrukturu dostupnou prostřednictvím Shellu.

### 3. Schválené produktové požadavky

#### Centrální nastavení

Plnohodnotná obrazovka Shellu dostupná přes ozubené kolečko.

Navrhované sekce:

- Obecné
- Vzhled
- Moduly
- Profily
- Zálohování
- Úložiště
- Diagnostika
- O aplikaci

Využij existující prvky Shellu. Nevytvářej duplicitní funkcionalitu. Zachovej praktická lokální nastavení jednotlivých modulů.

#### Konfigurační infrastruktura

- Společný technický základ.
- Samostatná datová úložiště jednotlivých modulů.
- Verzování datových schémat a bezpečné migrace.
- Atomický zápis tam, kde jej úložiště umožňuje.
- Detekce poškozených a externě změněných dat.
- Ochrana před souběžnými zápisy.
- Bezpečné výchozí hodnoty bez automatického přepsání poškozených dat.
- Oddělení uživatelských dat od regenerovatelných dat.

Prověř možnosti využití existujících implementací ShellSettingsStore a CalendarStore.

#### Pracovní profily

Společná implementace, nikoliv společná data profilů.

Každý modul vlastní své profily, jejich parametry a validaci.

Požadované funkce:

- Vytvořit, přejmenovat, duplikovat a odstranit.
- Nastavit výchozí profil.
- Zapamatovat poslední aktivní profil.
- Rychlé přepínání přímo v modulu.
- Centrální správa profilů.
- Export a import.
- Indikace neuložených změn aktivního profilu.
- Explicitní uložení změn bez automatického přepisování uloženého profilu.

Prověř existující předvolby a možnosti jejich sjednocení bez ztráty funkcionality.

#### Globální záloha

Jeden přenositelný, verzovaný JSON soubor.

Výchozí rozsah zahrnuje všechny současné komponenty:

- Shell – nastavení a preference.
- Rozcestník – položky, skupiny, oblíbené a nastavení.
- Image Converter – nastavení a profily.
- XML Feed Explorer – feedy, skupiny, zdroje, sémantické schéma, mapování, potřebné revize, politiky a konfigurace.
- Kalendář – všechny poznámky, stabilní identifikátory a pořadí.
- Budoucí moduly prostřednictvím společného registračního kontraktu.

Uživatel může jednotlivé komponenty z exportu vynechat.

Záloha neobsahuje cache, indexy, XML snapshoty, stažené obrázky, provozní logy ani přihlašovací údaje.

Přihlašovací údaje řeš odděleně. Prověř také možnost výskytu tajných údajů přímo v URL nebo konfiguraci zdrojů.

#### Automatické zálohy

- Povinná záloha před obnovením dat.
- Povinná záloha před migrací datového schématu.
- Volitelné pravidelné zálohování.
- Nastavitelná cílová složka.
- Výchozí retence 10 automatických záloh.
- Budoucí podpora zálohování před aktualizací aplikace.

Rozlišuj ruční a automatické zálohy. Retence nesmí odstraňovat ruční zálohy ani cizí soubory.

Prověř bezpečnost zápisu na NAS, síťová a synchronizovaná úložiště. Lokální automatická záloha nesmí být závislá na dostupnosti vzdáleného úložiště.

#### Obnovení dat

- Selektivní výběr obnovovaných komponent.
- Režim nahrazení.
- Režim bezpečného sloučení.
- Náhled změn před potvrzením.
- Detekce konfliktů.
- Kontrola integrity, kompatibility a referencí.
- Bezpečnostní záloha před obnovou.
- Obnova původního stavu při selhání.
- Ochrana před přepsáním neznámých nebo nepodporovaných dat.
- Přemapování absolutních cest při přenosu mezi počítači.

Selektivní výběr komponent musí fungovat v obou režimech obnovy.

Neprohlašuj obnovu přes více nezávislých úložišť za atomickou bez odpovídajícího mechanismu. Navrhni obnovitelný postup i při pádu procesu.

#### Specifické požadavky modulů

Rozcestník: zachovat kompatibilitu s původním samostatným Rozcestníkem, jeho schématem a ochranou souběhu.

XML Feed Explorer: logický export konfigurace z SQLite. Nekopírovat živou databázi jako běžnou přenositelnou zálohu. Zachovat vazby, stabilní ID a bezpečnostní pravidla importu. Nepřenášet místní důkazy a síťová oprávnění jako automaticky platná.

Kalendář: poznámky jsou nenahraditelná uživatelská data. Zachovat jejich obsah, identifikátory a pořadí.

### 4. Rozdělení etapy

| Blok | Obsah |
|---|---|
| SPB-01 | Audit současných datových úložišť a návrh architektury |
| SPB-02 | Společný konfigurační engine |
| SPB-03 | Engine pracovních profilů |
| SPB-04 | Globální formát zálohy JSON |
| SPB-05 | Bezpečná obnova, slučování a přemapování cest |
| SPB-06 | Uživatelské rozhraní |
| SPB-07 | Integrace Shellu a jednotlivých modulů |
| SPB-08 | Kvalifikace, migrace a regresní testy |

Každý blok musí být samostatně předatelný mezi Codexem a Claude.

### 5. Aktuální úkol – pouze SPB-01

Nezahajuj implementaci dalších bloků.

Proveď audit skutečného zdrojového kódu a vytvoř `docs/SETTINGS_PROFILES_BACKUP.md`.

Dokument musí obsahovat:

1. Kompletní schválené zadání této etapy.
2. Inventář existujících datových úložišť, jejich vlastníků, cest, schémat a životního cyklu.
3. Inventář existujících profilů, předvoleb a importních/exportních mechanismů.
4. Rozdělení dat na uživatelská, konfigurační, citlivá, provozní a regenerovatelná.
5. Analýzu existujících mechanismů bezpečného zápisu a ochrany souběhu.
6. Návrh společných služeb, rozhraní, závislostí a registračního mechanismu.
7. Návrh formátu zálohy včetně verzování a integrity.
8. Návrh obnovovacího protokolu, řešení konfliktů a zotavení po pádu.
9. Návrh migrací a kompatibility stávajících dat.
10. Detailní plán implementačních bloků SPB-02 až SPB-08 s akceptačními kritérii.
11. Rizika, otevřená rozhodnutí a doporučený rozsah testování.
12. Sekci Stav předání.

Upřednostni rozšíření existující architektury před zaváděním nové. Odliš ověřené skutečnosti od návrhů.

V SPB-01 neměň produkční kód, datová schémata, verze komponent ani existující uživatelská data.

Před commitem a pushem předlož výsledek auditu ke schválení.

Neprováděj merge do main.

Po dokončení SPB-01 zastav práci a předlož výsledky k architektonickému review.

## Audit zdrojového kódu

Základ auditu je `9aa4394b82138de1996d6a193b63d171608e1082` na `feature/settings-profiles-backup`, shodný s ověřenou špičkou `origin/main` při zahájení. Inventář vychází z implementací ve větvi a z dokumentace jejich životního cyklu. Cesty níže jsou šablony z kódu. `<hub>` označuje `%LOCALAPPDATA%\RadimHub`, `<xml>` označuje `<hub>\Modules\XmlFeedExplorer`. `HubPaths` může pro testy dostat jiný kořen. Založení modulu obvykle čeká na první otevření a host pak uchovává jeho obrazovku v paměti. [HubPaths](../src/RadimHub.Core/HubPaths.cs) · [ModuleHost](../src/RadimHub.Core/ModuleHost.cs) · [Architektura](ARCHITECTURE.md) · [Úložiště](DATA_STORAGE.md)

### Úložiště, schémata a životní cyklus

| Vlastník a cesta | Uložený obsah a schéma | Životní cyklus a ochrany v současném kódu |
|---|---|---|
| Shell, `<hub>\Shell\settings.json` | JSON schéma 1, camelCase. Motiv, geometrie normálního okna a maximalizace. | Načtení při konstrukci okna. Uložení po potvrzení změny motivu a při řízeném zavření. Neplatné schéma, neznámé nebo duplicitní klíče, chybné hodnoty nebo chyba čtení blokují zápis, dočasně platí výchozí hodnoty. Chybějící soubor je samostatný stav. Při zápisu se používá SHA-256 původních bajtů, soubor v cílové složce, `CreateNew`, `WriteThrough`, `Flush(true)` a `File.Move` s přepsáním jen při dříve existujícím cíli. |
| Rozcestník, `%LOCALAPPDATA%\Rozcestnik\links.json` | JSON schéma 4 původní aplikace. Položky se stabilními ID, názvy, cíle, skupiny, ikony a barvy, řazení, pohledy a hodnoty počtu sloupců včetně nastavení po skupinách. Rozšiřující JSON pole jsou součástí kompatibility. Model neobsahuje samostatné pole ani kolekci oblíbených, existující oblíbené odkazy může uživatel organizovat běžnými skupinami. | Daná lokální cesta je výjimka z modulového adresáře. `LoadOrCreate` při otevření může založit výchozí data nebo po syntaktické chybě vytvořit přesnou kopii `links.corrupt-*.json` vedle originálu. Starší i novější schéma aktivní čtečka odmítá. Úpravy ukládá průběžně přes `LinkStore`. Store validuje, normalizuje oddělený kandidát, kontroluje otisk, používá výhradní dočasný soubor a flush před přesunem. Sdílený mutex `AppInstance.MutexName` drží modul od inicializace do Dispose, včetně pobytu na Domů. |
| Image Converter, `<hub>\Modules\ImageConverter\image-converter-settings.json` | JSON bez čísla schématu. `ImageBatchSettings` obsahuje konverzi, výstupní režim a složku, podsložku, kolize a parametry dávky. Workspace navíc ukládá `CollisionPolicyConfigured` a `PreviewLayout` (viditelnost a rozměry náhledu). | Načtení při otevření, zápis po potvrzení pokročilého nastavení a při ukončení. Starý `Skip` bez příznaku `CollisionPolicyConfigured` se čte jako `Overwrite`. Neplatný dokument může skončit náhradní konfigurací bez trvalého zablokování zápisu. Jedinečný dočasný soubor a přesun s přepsáním existují, chybí porovnání s načtenými bajty, zápis bez přepsání při prvním uložení a explicitní flush na disk. |
| Kalendář, `<hub>\Modules\Kalendar\calendar.json` | Striktní JSON schéma 1. `nextSequence` a úplné poznámky `id`, `sequence`, `text`, `from`, `to`, `kind`. GUID a pořadí musí být unikátní, další pořadí přesahuje uložená. | `CalendarStore` načítá při otevření. `CalendarBook` publikuje nový neměnný dokument v paměti až po úspěšném zápisu změny. Editor potvrzuje koncept i při odchodu/zavření, při selhání chrání text v editoru nebo nabízí kopii. Store má obdobný temp + flush + SHA-256 + move jako Shell, detekuje i zmizení již načteného souboru. Poškozený nebo neznámý dokument vrátí prázdný pohled s blokací zápisu. Vrácení smazání je krátkodobé v paměti. |
| XML Feed Explorer, `<xml>\workspace.json` | JSON verze 2. Čte 1 i 2, layout čte ve 2. Sekce a skupina, search, splittery, sloupce, stránkování, režimy stromu, vybraný feed, rozsah aktualizace, konfigurace analýz, pravidla kvality a knihovny předvoleb. Některé hodnoty odkazují na ID z katalogu. | Při otevření se načte pod limitem 512 KiB. Neplatný kořen nebo nepodporované schéma brání uložení z nové instance store, neplatná vnořená část může přejít na výchozí. Workspace řadí požadavky na uložení do posloupnosti úloh. Store porovnává původní bajty a publikuje flushnutý temp přes move bez přepsání při prvním vytvoření. Záruka pořadí platí uvnitř této instance workspace. |
| XML Feed Explorer, `<xml>\library\feed.db` a SQLite sidecary `-wal`, `-shm` | `application_id=0x52484642`, `user_version=12`. V jedné DB žijí definice i provozní a odvozená data, viz níže. | Pozdní otevření na pevném lokálním svazku s kontrolami přesměrování, transakční migrace 1→12, `quick_check` a `foreign_key_check`, poté požadavek na WAL. `Session` používá FK, `synchronous=FULL` a parametrizované dotazy. Konstruktor při otevření starší DB migruje bez integrované předmigrační kopie. Plánovač, akvizice a indexace mají vlastní zámky operací, katalog má běžné transakce. |
| XML Feed Explorer, `<xml>\secrets\<id>.dpapi` | `SourceSecret` zabalený DPAPI CurrentUser. Hlavní katalog drží odkaz `SecretId`. Uložitelné jsou například heslo, token, soukromá query a soukromá část cesty URL. | `SecretVault` zapisuje unikátní soubory přes `CreateNew` a flush. `ConfigureFeed` zapisuje reference v transakci a po chybě provádí úklid nepoužitých obálek podle dostupnosti. |
| XML Feed Explorer, `<xml>\snapshots\<hash>.xml`, `staging\` (včetně `analysis\`, `quarantine\`), `viewer\` | XML cache identifikovaná SHA-256, kandidáti akvizice, dočasné soubory náhledu, pomocné relační SQLite analýz, provozní karanténa a zámky. | Publikace snapshotů a zotavení používají vlastnictví souborů, práci s žurnálem, očekávaný hash a kontrolu identity. Analytické relace a viewer mají vlastní životnost a úklid. `WorkFiles`, `SnapshotFiles`, piny a generace v katalogu jsou s nimi provázané. |
| Soubory mimo spravovaný kořen | Originály a výstupy převodu, vstupní feedy, XLSX/CSV/JSON vytvořené uživatelem, uložené stažené obrázky a případné manifesty. | Jde o vstupy a výsledky na cestách zvolených uživatelem. Backup přenese podporovanou referenci nebo nastavení cesty, při exportu ani obnově tyto cíle neprochází a neupravuje. |

Zdrojové opory k tabulce. [ShellSettingsStore](../src/RadimHub.Core/ShellSettingsStore.cs) · [MainForm](../src/RadimHub.Shell/MainForm.cs) · [LinkData](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/LinkData.cs) · [LinkStore](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/LinkStore.cs) · [RozcestnikModule](../src/Modules/Rozcestnik/Rozcestnik.Module/RozcestnikModule.cs) · [ConverterWorkspace](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.cs) · [BatchModels](../src/RadimHub.ImageProcessing/BatchModels.cs) · [CalendarStore](../src/Modules/Kalendar/Data/CalendarStore.cs) · [CalendarDocument](../src/Modules/Kalendar/Data/CalendarDocument.cs) · [CalendarBook](../src/Modules/Kalendar/Data/CalendarBook.cs) · [ExplorerSettings](../src/Modules/XmlFeedExplorer/ExplorerSettings.cs) · [ExplorerWorkspace](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) · [Catalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [SecretVault](../src/RadimHub.XmlFeeds/SecretVault.cs) · [WorkJournal](../src/RadimHub.XmlFeeds/WorkJournal.cs)

Inventář katalogu vychází z DDL a migrací, protože [XML_FEED_STORAGE.md](XML_FEED_STORAGE.md) místy popisuje návrhové tabulky. Závislosti pro přenos a zotavení jsou tyto.

| Oblast katalogu | Tabulky a hranice přenosu |
|---|---|
| Knihovna | `Feeds` (definice i místní revize a stav akvizice), `FeedGroups`, `FeedGroupMembers`, `FeedSources` (konfigurační JSON a pořadí zdrojů), `UpdatePolicies`. Přenos zahrnuje vztahy a stabilní ID a pouze schválené konfigurační sloupce. |
| Sémantika a mapování | `SemanticCategories`, `SemanticSchemaGroups`, `SemanticSchemaFields`, `SemanticSchemaOptions`, `MappingProfiles`, `MappingRevisions`, `MappingRecordKeys`. Přenos zahrnuje uživatelskou konfiguraci, stabilní identitu, vazby, plány, jednotky i transformace a potřebnou historii revizí. Příznaky potvrzení a doklady jsou místní. |
| Pozorování a místní historie | `FeedAcquisitions`, `StructureHistory`, `StructureComparisons`, `StructureObservations`, `ObservationRevisions`, `ObservationChanges`, `StructureMonitorEvents`, `UpdateAttempts`, `GenerationCosts`. Historie může být uživatelsky hodnotná i po změně zdroje, proto je mimo rozsah výchozí přenosné zálohy a zůstává chráněná v lokální bezpečnostní kopii při obnově či migraci. Oddělit ji od sémantické definice a revizí mapování. |
| Regenerace a provoz | `Snapshots`, `Validators`, `SnapshotFiles`, `WorkFiles`, `FeedGenerations`, `GenerationPins`, `GenerationOrigins`, `IndexBodies`, `UnusedBodies`, `StructurePaths`, `Records`, `IndexedValues`, `ValueFTS`, `ValueTrigram` a pomocné indexy. Přenos konfigurace tyto závislosti nenese. U obnovy se dotčená odvozená data odpojí nebo později znovu vytvoří výhradně řízenou cestou katalogu. |

Opory ke katalogu. [MappingCatalog](../src/RadimHub.XmlFeeds/MappingCatalog.cs) · [MappingEditorCatalog](../src/RadimHub.XmlFeeds/MappingEditorCatalog.cs) · [SemanticSchema](../src/RadimHub.XmlFeeds/SemanticSchema.cs) · [UpdateCatalog](../src/RadimHub.XmlFeeds/UpdateCatalog.cs) · [UpdatePolicy](../src/RadimHub.XmlFeeds/UpdatePolicy.cs) · [ObservationHistory](../src/RadimHub.XmlFeeds/ObservationHistory.cs) · [StructureMonitor](../src/RadimHub.XmlFeeds/StructureMonitor.cs) · [IndexCatalog](../src/RadimHub.XmlFeeds/IndexCatalog.cs) · [H3](XML_FEED_EXPLORER_PHASE_H3.md)

### Předvolby, profily a stávající výměna dat

| Komponenta | Ověřená funkce a formát | Závěr pro návrh adaptace |
|---|---|---|
| Shell | Ozubené kolečko otevře dialog pro motiv. Samostatný `AboutDialog` zobrazuje informace o aplikaci a explicitně registrovaných modulech. Motiv se šíří přes `ApplyTheme`. Uživatelské profily ani výměna konfigurace zde nejsou. | Využít existující navigační vstup, nastavení motivu a data dialogu O aplikaci. |
| Rozcestník | Globální výchozí pohled a nastavení pohledů po skupinách (Tiles/List/Condensed). Hromadný import přetažených cest s kontrolou kolizí a dialogem přidává položky, schéma výměny profilů nemá. Ruční kopie osobního JSON a jeho chybové kopie vycházejí ze schématu 4. | Profily omezit na pracovní preference pohledu a výběru. Skupiny, odkazy i přetažení zůstanou v jejich stávajícím datovém modelu. |
| Image Converter | Jedna naposledy uložená konfigurace a editace s potvrzením/stornem. `ImageConversionPresets` v enginu jsou statické tovární hodnoty. Modul v prověřených vstupních bodech nemá vlastní knihovnu pojmenovaných profilů. Export výsledků dávky do CSV a volba vstupů jsou pracovní operace. | Převzít `ImageBatchSettings` a validaci. Uložený profil bude mít jiný životní cyklus než aktuální dávka nebo volby rozložení náhledu. |
| Kalendář | Čte a zapisuje poznámky, při zavírání řeší rozepsaný text. Dokumentace popisuje ruční zálohu souboru při vypnuté aplikaci. Týden, vyhledávání a krátkodobé vrácení smazání jsou pracovní stav. | Přenos poznámek přes stávající dokument. Smysluplný rozsah případných kalendářových profilů vyžaduje produktové rozhodnutí. |
| XML Explorer, export dat | `ExportCenter` rozlišuje profily podle zdroje. Uloží a smaže profil, nabízí tovární výchozí hodnoty a čte a zapisuje profil v JSON. CSV/XLSX výstupy jsou data exportu, načtení JSON profilu do editoru je oddělená operace. | Registrovat každou rodinu profilů jednou a zachovat její omezení i existující importy. |
| XML Explorer, obrázky a obohacení | Správce obrázků má výběr, explicitní uložení, duplikaci, přejmenování, smazání, návrat k výchozím hodnotám a samostatný JSON schéma 1. Obohacení ukládá, kopíruje, přejmenovává a maže pojmenované předvolby ve workspace. Vložení schránky/CSV je vstup analýzy. | Převést knihovny se stabilními ID, společné operace použít i v místním rozhraní. Konfiguraci pravidel kvality, filtrů a historie převzít jako preference, dokud daný modul nedefinuje vlastní pojmenovaný typ. |
| XML Explorer, schéma a mapování | UI sahá na oddělený export/import sémantického schématu (v1–2) a konfiguraci mapování (v1–3). Mapování má `ProfileId`, neměnné publikované revize a nové revize při úpravách s vlastním ověřením. | Znovu použít validátory a serializaci domény. Centrální správa se na potvrzení mapování předá jeho editoru. |
| XML Explorer, katalog | `FeedCatalog.Export/Import` je knihovní rozhraní oddělené od exportu výsledků v UI. Export tvoří konfiguraci v3 nebo v4 s politikami, čte import v1–4 s omezeními. Volitelná historie má vlastní limity. Import provádí transakční upsert skupin a feedů a některé kolize revizí odmítne. | Převzít doménová pravidla a SQL pomocné operace, doplnit skutečný náhled, konfliktový plán a kompletní logický výřez. |

Opory k předvolbám. [Shell UI](SHELL_UI_UX.md) · [Rozcestník](ROZCESTNIK_INTEGRATION.md) · [DroppedLinkImport](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/DroppedLinkImport.cs) · [Návod Image Converteru](IMAGE_CONVERTER_USER_GUIDE.md) · [ImageConversionPresets](../src/RadimHub.ImageProcessing/Models.cs) · [Návod Kalendáře](KALENDAR.md) · [ExportCenter](../src/Modules/XmlFeedExplorer/ExportCenter.cs) · [ProductImageManager](../src/Modules/XmlFeedExplorer/ProductImageManager.cs) · [EnrichmentSection](../src/Modules/XmlFeedExplorer/EnrichmentSection.cs) · [QualitySection](../src/Modules/XmlFeedExplorer/QualitySection.cs)

Stávající export katalogu odstraní `SecretId`, ale serializuje zbývající vlastnosti zdrojů a celé definice revizí včetně místního potvrzení a důkazu. Import nových či změněných zdrojů ukládá `ApprovalRequired=true`, u shodného dříve schváleného může zachovat místní stav. Importované nové revize jsou drafty, u shodné místní revize se může uchovat místní potvrzení. Formát katalogu samostatně nepokrývá editory úplného sémantického schématu a klíčů z `MappingRecordKeys` ani soubor workspace. Obnovu pouze přes stávající `FeedCatalog.Import` proto nelze použít jako implementaci schváleného rozsahu. [Catalog.Export/Import](../src/RadimHub.XmlFeeds/Catalog.cs) · [MappingBackup](../src/RadimHub.XmlFeeds/MappingCatalog.cs) · [Model zdroje](../src/RadimHub.XmlFeeds/Models.cs)

### Klasifikace a současné záruky

| Třída | Příklady | Zacházení v návrhu |
|---|---|---|
| Uživatelská | Poznámky Kalendáře, odkazy a skupiny, vlastní definice feedů, skupin, mapování a sémantických polí, uložené profily. | Výchozí přenosný export všech registrovaných komponent. Zachovat identitu, pořadí a reference. |
| Konfigurační | Motiv a geometrie, pohledy Rozcestníku, konverze a výstupní volby, workspace a politiky aktualizace, indexace a retence. | Přenos přes schéma vlastníka. Cesty, odkazy a monitorové rozložení vyžadují zvláštní zacházení při přenosu. |
| Citlivá | Přístupové údaje a odkazy na vault, tokeny v URL včetně segmentů cesty, síťová oprávnění a místní důkazy. Text poznámek, názvy, cesty a pravidla mohou soukromé údaje obsahovat také. | Credential ani oprávnění do přenosu vůbec nepatří. Osobní uživatelský obsah zůstává v podporovaných datech a UI jej označí jako čitelný v exportu. Diagnostika zobrazí jen kódy, složku záloh a bezpečná metadata. |
| Provozní | Výsledky úloh, akvizice, síťové validátory, relace, zámky, žurnály, lokální historie katalogu, počty a chyby. | Výchozí export je vynechá. Povinná lokální kopie chrání data potřebná pro návrat před konkrétní změnou. |
| Regenerovatelná | Snapshoty, indexy, pomocné DB, náhledy, metadata složek, pracovní soubory a stažené obrázky. | Vynechat z přenosné zálohy. Praktická znovuvytvořitelnost snapshotu závisí na dostupnosti a obsahu originálu. Při obnově ponechat potřebné místní objekty a odložit úklid za dokončení operace. |

- Zápisy Shellu, Kalendáře, Rozcestníku a XML workspace zmírňují riziko ztráty dat při chybě zápisu do temp a odhalí již nastalou změnu originálu. Porovnání před move samo o sobě ponechává okno pro zápis nekooperujícího procesu. Single-instance Shellu chrání běžné spuštění aplikace, úložiště z něj samostatný mezi­procesový protokol nezískávají. [Shell startup](../src/RadimHub.Shell/Program.cs) · [Úložiště](DATA_STORAGE.md)
- Zámek Rozcestníku má původní rozsah `Local\` pro jednu Windows relaci. Připojení v jiné relaci či externí editor mohou použít tentýž soubor mimo tento protokol. Samostatný Rozcestník drží singleton stejným způsobem i při skrytém okně. [AppInstance](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/AppInstance.cs) · [Integrace a omezení](ROZCESTNIK_INTEGRATION.md)
- XML akvizice, index a plánovač drží `acquisition.lock`, `index-writer.lock` a `updates.lock`. SQLite WAL řídí souběh uvnitř databáze. Žádný z těchto zámků samostatně nepokrývá všechny zápisy katalogu, workspace a ostatních komponent. [FeedAcquirer](../src/RadimHub.XmlFeeds/FeedAcquirer.cs) · [IndexCatalog](../src/RadimHub.XmlFeeds/IndexCatalog.cs) · [UpdateScheduler](../src/RadimHub.XmlFeeds/UpdateScheduler.cs) · [SQLite WAL](https://sqlite.org/wal.html)

## Návrh architektury pro review

### Služby, závislosti a registrace

Názvy rozhraní popisují odpovědnosti pro review. Veřejný kontrakt zúží implementace podle prvních adaptérů. Shell dál explicitně sestavuje služby v `Program`, `ModuleHost` řídí životní cyklus UI, Contracts nese malé volitelné kontrakty a Core obsahuje koordinaci. Modul vlastní datové typy, limity, validaci, překlad schématu a pravidla konfliktů. Doménové projekty se neodkazují na Shell či jiný modul. Počáteční návrh ponechává povinný `IModule` i modulové API 1. [Contracts](../src/RadimHub.Contracts/Modules.cs) · [Program](../src/RadimHub.Shell/Program.cs) · [Architektura](ARCHITECTURE.md)

| Služba nebo rozhraní | Vlastník a odpovědnost |
|---|---|
| Úložiště verzovaného dokumentu | Sdílený technický kód pro načtení, otisk původních bajtů, souběh, porovnání revize, zápis přes temp, ukládání a obnovitelnou migraci. Typovaný kodek vlastníka vrací validovaný dokument a vlastní klasifikaci chyby. Prvními referenčními klienty jsou Shell a Kalendář. Sdílenou mechaniku dát do úzké knihovny bez WinForms, pokud by využití z modulů vyžadovalo závislost na Core. Složení služeb a provozní orchestrace jsou v Core. |
| Registr komponent a volitelný poskytovatel adaptérů | Core registruje Shell pod rezervovaným ID `Shell` a moduly podle stabilního ID `ModuleInfo.Id`. Explicitně sestavený adaptér nebo opt-in rozhraní modulu nabídne schopnosti nastavení, profilů a backup/restore. Registr ověří unikátnost ID bez ohledu na velikost písmen a rozsah deklarovaných formátů. Přijímá jen adaptéry registrované lokálním Shellem. |
| Adaptér komponenty pro zálohu a obnovu | Dokáže pod zámkem číst validovaný přenosný stav i jeho revizi, analyzovat příchozí payload bez změny úložiště, připravit plán nahrazení/sloučení s validací a odkazy, zaznamenat původní lokální podobu, provést přechod a ověřit nebo vrátit výsledek. Zajišťuje zotavení i bez inicializace UI a hlásí obsazenost, blokaci, migraci nebo potřebu restartu. |
| Schéma rodiny profilů a služba profilů | Každá rodina má klíč `(componentId, profileKind)`, vlastní typ obsahu a validátor, formát a případný tovární preset. Sdílená služba řídí operace se záznamy, revizi pro souběh, import/export a pracovní koncept. Centrální a místní UI používají stejnou instanci služby nad jedním autoritativním úložištěm. |
| Koordinátor a automatické zálohy | Core spravuje registry, limity a politiku exportu, ochranu proti souběžným operacím, retenci, žurnál a zotavení. Shell předá notifikace do stávajícího stavového panelu a UI, používá `ITaskService` pro práci na pozadí s plnou životností úlohy. Zápis konfigurace záloh je samostatný lokální dokument Shellu, aby jej běžná selektivní obnova motivu nebo geometrie nepoužila bez potvrzení. |

Registrace adaptéru vrátí dostupnost a metadata i pro neotevřený modul. Přednost má čistý přístup k dokumentu, jenž nezakládá výchozí data, neprovádí migraci a nespouští plánovač nebo síť. `LinkStore.LoadOrCreate` a konstruktor `FeedCatalog` proto potřebují zvláštní čtecí vstup se společným validátorem. Modul bez adaptéru se zobrazí jako nepodporovaný. Registrace dalšího modulu vyžaduje komponentové ID, adapter a test jeho kontraktu, formát Shellu se kvůli tomu měnit nemusí.

Základ úložiště rozliší stavy chybí, validní, vyžaduje migraci, poškozený, nepodporovaný, externě změněný a dočasně nepřístupný. Pouze potvrzené chybění či úspěšně validovaný stav dovolí běžný zápis. Výchozí režim čtení při jiné chybě může vyplnit UI, jeho data jsou jen v paměti. Revize je stav absence nebo otisk bajtů, u SQLite transakční revize či otisk úplného dotčeného výřezu. Zápis pod per-store zámkem porovná očekávaný stav, validuje kandidáta a na podporovaném lokálním svazku jej zveřejní jednou operací ve stejné složce. Kolize prvního vytvoření končí chybou bez přepsání.

Navržený souběh používá zámek celého datového kořene pro obnovu/migraci a jednotné pořadí při získávání zámků úložišť podle komponent a podúložišť. Běžné zápisy musejí používat stejnou bránu, pro více procesů zámek založený na výhradním otevřeném souboru v ověřeném lokálním adresáři. Podporované kooperující procesy přirozeně uvolní handle při pádu. Před obnovou se zastaví nové zápisy a doběhnou držitelé, včetně XML akvizice, plánovače, workeru, indexace a rozpracovaných uložení. U Rozcestníku původní mutex zůstane nutný, adaptér ho využije přes existujícího vlastníka nebo ho získá přes stejný protokol po dobu operace. Thread-affine zámek nelze převzít a uvolnit na různých vláknech. Verzi dat kontrolovat těsně před publikací a znovu při zotavení. Nekooperující editace, další relace původního EXE, fyzická ztráta média nebo přesměrované datové kořeny zůstávají explicitní hranicí záruk.

### Pracovní profily

- Dokument rodiny má svou verzi, stabilní GUID záznamů, název, verzi payloadu, modulový payload a volitelný `defaultId` / `lastActiveId`. Jméno je po ořezu unikátní uvnitř rodiny podle jedné dokumentované bezkulturní konvence. Aktuální výchozí volba se bere z posledního platného aktivního ID, poté z výchozího a poté z továrního stavu. Smazání upraví odkazy v téže operaci. Duplikace přidělí nové ID.
- Profil v úložišti je oddělený od pracovního konceptu v paměti. Při úpravě se porovnává modulový normalizovaný payload. Přepnutí, odchod, obnovení dat nebo aktivace z druhého UI nabídnou uložit, zahodit nebo zůstat, pokud by koncept zanikl. Jméno, výchozí profil a poslední výběr se mění samostatnými operacemi. Běžné nastavení modulu může mít vlastní dosavadní pravidla automatického ukládání, uložení pojmenovaného profilu je vždy explicitní. Aktivní dávka používá svůj původní snapshot.
- Individuální export profilu je obálka se stabilním ID komponenty, rodiny a záznamu, verzí formátu a payloadem. Import validuje a nabízí stejná pravidla konfliktů jako globální obnova. U XML zůstanou čitelné stávající formáty exportních a obrázkových profilů i vstupní tok mapování. Převzaté profily se migrují jednou a projeví se v obou UI, aby je později staré ukládání workspace neobnovilo.

### Přenosný formát a automatické zálohy

Jeden UTF-8 JSON soubor. Obálka `format="radimhub-backup"` a `formatVersion=1` nese objekt `body` s `backupId` (UUID), `createdUtc` (čas ISO 8601 v UTC), `kind` (`manual` nebo `scheduled`) a polem `components`. Každý záznam má `id`, celé kladné číslo `payloadVersion` a objekt `payload`. Komponentová verze aplikace smí být informativní, dostupnost se rozhoduje podle verze payloadu. Vynechaná komponenta chybí v seznamu. Vybraný podporovaný prázdný stav má explicitní validní payload, případná absence původního souboru je samostatný stav lokálního návratu. Případná přenosná kopie pořízená před obnovou nebo migrací používá tutéž obálku, evidenci důvodu a interních artefaktů vlastní lokální správce kopie.

Návrh integrity používá `integrity.algorithm="SHA-256"` a `integrity.bodySha256`. Formát 1 hashuje přesnou UTF-8 sekvenci kořenové hodnoty `body` od otevírací po zavírací složenou závorku, včetně vnitřních mezer. Zapisovač zapíše ty samé bajty jednou, čtečka ověří rozsah tokenů před deserializací payloadů a nepřepočítává formátování. Změna bajtů těla úmyslně zneplatní kontrolu. SHA-256 ověřuje integritu, původ souboru ověření neprokazuje. Neznámá obálka nebo nesouhlasící hash blokují import všech komponent. Neznámé ID nebo nepodporovaný payload se po ověření obálky zobrazí jako nepoužitelný a ostatní položky zůstanou volitelné. Čtečka před stagingem omezí bajty, zanoření, velikosti položek a počty, odmítne duplicitní klíče a ID, neplatné typy a příliš velké vstupy. Stávající limity modulů se uplatní i uvnitř zálohy. Konkrétní čísla společných limitů ověří SPB-04/SPB-08 na syntetických datech s rezervou pro existující katalogy a Kalendář.

Export ve výchozím stavu vybere Shell, Rozcestník, Image Converter, XML Feed Explorer i Kalendář. Před zápisem získá konsistentní snapshot uvnitř každé komponenty, včetně vazby XML workspace a katalogu. Zvolený rozsah je vidět v náhledu. Nedostupný adaptér nebo nečitelná data se hlásí jako chyba zvoleného rozsahu s možností dotčenou komponentu výslovně odškrtnout. Běžný export může číst různé komponenty v různých okamžicích, jejich vzájemné odkazy stávající schémata nemají. Bezpečnostní kopie pro obnovu vzniká ve chvíli, kdy je celý výběr už pod bránou pro zápis.

Přenosný payload skládají povolovací seznamy. XML přenese pořadí, konfiguraci zdrojů, politiky, sémantické schéma a potřebné revize včetně záznamových klíčů. Z katalogu nepřebírá schválení, `SecretId`, důkazy a síťové piny. `Auth` / `PrivateQuery` lze vyjádřit jako požadavek na místní doplnění, bez přenosu hodnot. Současný `Policy.Validate` zakazuje query, fragment a userinfo v katalogovém HTTP endpointu, sám však nedokáže poznat token v libovolném segmentu cesty. V konzervativním přenosném formátu exportovat citlivou nebo neklasifikovanou adresu jako neaktivní položku vyžadující místní doplnění. Zachová se její stabilní ID a priorita. Před spuštěním importovaného feedu schválí uživatel zdroje a případné mapování na cílovém PC. Tuto reprezentaci musí podporovat nový adaptér, dnešní validátor očekává platnou neprázdnou adresu. Stejná zásada místního potvrzení se uplatní v předvolbách stažení obrázků, kde `DownloadNetworkOptions.AllowPublicHttp` rozšiřuje síťová oprávnění. [Parametry stahování](../src/RadimHub.ImageDownloading/DownloadNetwork.cs)

Stejnou kontrolu musí projít odkazy Rozcestníku a další strukturovaná pole pro URL. Vložení plné adresy s autentizací nebo podpisem do zálohy nesmí být řešením neznámého tvaru odkazu. U rozšiřujících polí schématu 4 identifikovat povolené přenositelné rozšíření. Neznámá mohou zůstat v místním originálu a v omezené lokální kopii. Pokud adaptér neumí bezpečně přenést nebo zachovat jejich význam při nahrazení, komponentu nepovolí bez vyřešení v náhledu. Volné texty jako obsah poznámek jsou přesná uživatelská data. UI upozorní na jejich čitelnost a export je nebude svévolně redigovat. [Policy.Validate](../src/RadimHub.XmlFeeds/Models.cs) · [SourceEditor](../src/Modules/XmlFeedExplorer/SourceEditor.cs) · [LinkData](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/LinkData.cs)

| Druh | Uložení a životnost |
|---|---|
| Ruční přenosná | Jednorázový zvolený cíl a rozsah. Cíl má jedinečné jméno, případné přepsání je samostatně potvrzené a ověřené na daném typu úložiště. Retence se jí nedotýká. |
| Plánovaná automatická | Volitelná a výchozí vypnutá. Shell kontroluje splatnost při startu a za běhu, dohání nejvýše jeden termín, používá jeden souběžný běh a ukládá čas posledního ověřeného úspěchu. Nejprve dokončí lokální snapshot a volitelně publikuje kopii do nastavené složky. Naplánovaný běh mimo dobu spuštění aplikace nevyžaduje Windows službu. |
| Povinná před obnovou a migrací | Navržený lokální adresář `<hub>\Backups\Automatic` na ověřeném svazku. Vznikne ověřený bod návratu všech zapisovaných úložišť, jehož přesnost odpovídá účelu obnovy. Pro funkční čitelný stav lze vytvořit i přenosný výřez. Interní kopie pro návrat může obsahovat původní bajty a lokální SQLite snapshot s místními vazbami. Drží se v odděleném zabezpečeném prostoru účtu, neproudí do NAS ani do synchronizace. Trezor zůstává na místě, jeho případný úklid až po ověřeném dokončení. Rozhodnutí o nečitelných nebo potenciálně citlivých datech viz níže. |

Výchozí retence uchovává 10 spravovaných automatických záloh. Použije vyhrazený podadresář a trvalou evidenci vlastnictví s ID, druhem, skutečnou cestou a otiskem. K rotaci dojde až po ověření nové kopie, položky použité aktivním zotavením jsou připnuté. Smazání může proběhnout pouze pro ověřenou vlastní automatickou zálohu v očekávaném umístění po kontrole skutečné cesty a identity. Ruční, neznámé, přesměrované a nepotvrzené soubory včetně nalezených po ztrátě evidence zůstanou zachovány. Důvod budoucí povinné zálohy před aktualizací půjde přidat bez závislosti na konkrétním upgraderu.

NAS, SMB a synchronizovaná složka jsou cíle pro přenosnou kopii. Každá publikace nejprve ověří lokální artefakt, poté kopíruje na unikátní temp ve složce cíle, flushne dle schopností cíle a znovu ověří cílový obsah před a po přejmenování bez kolize. Při odpojení před nebo po přejmenování může být výsledek vzdáleného zápisu neurčitý. Vyhodnotí se podle ID a hashe po opětovném připojení. Ověřená lokální přenosná záloha je už v té chvíli dostupná. Cizí či již dokončený soubor se kvůli nejednoznačné odpovědi nepřepíše. Ověřená kopie ve synchronizované složce vypovídá o místním souboru, stav kopie v cloudu je samostatný. Při obnově se externí soubor nejprve načte do lokálního kandidáta s kontrolou limitů a hashe. Skutečné garance publikace na konkrétním NAS a klientu synchronizace ověří SPB-08. Živý katalog a žurnál obnovy zůstanou na lokálním ověřeném svazku. [Microsoft FlushFileBuffers](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers) · [Microsoft MoveFileEx](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexa) · [SQLite WAL](https://sqlite.org/wal.html) · [Repozitář, scénáře SMB](IMAGE_CONVERTER_C4_PROPOSAL.md)

### Obnovovací protokol

Obnova přes nezávislá úložiště je koordinovaná série ověřených dílčích commitů s trvalým žurnálem. Katalog může mít transakci pro vlastní změny, celá sada může být mezi commity částečně zapsaná. Uživatelskému rozhraní se přechod zpřístupní až po ověření výsledku nebo původního stavu.

1. **Ověření vstupu a náhled.** Ověřit obálku, payloady, identity a odkazy, rozpočty a dostupnost adaptéru. Uživatel nastaví výběr pro jeden z režimů Nahrazení a Bezpečné sloučení. Náhled připraví seznam přidání, změn, odstranění a zachovaných položek, konflikty, přemapování, reference na místní data k novému ověření a případný restart. Podpis plánu váže hash zálohy, výběr, režim, řešení, mapování cest a výchozí revize všech zapisovaných podúložišť. Zrušení náhledu nemění aktivní data.
2. **Potvrzení a izolace.** Získat výhradní bránu, zajistit Rozcestník a pozastavit zapisovače. Vyjasnit neuložené koncepty, vyčkat na dokončení skutečné práce a přepočítat cílové revize i aktivační předpoklady. Při změně se vrátit k novému náhledu. Čtení cesty a validace pro import jsou bez síťových probe či otevírání uživatelských odkazů. Nevybrané komponenty a jejich úložiště jsou mimo zápisový plán i rollback.
3. **Lokální bod návratu.** Před prvním zásahem vytvořit a přečtením ověřit přesné původní bajty nebo stav absence jednotlivých souborů a konzistentní SQLite kopii přes Online Backup API pod blokací ostatních zapisovačů. Ověřit čitelnost, integritu, vazby, místo a pravomoci. Ponechat místní snapshoty, vault a další závislosti po dobu okna pro zotavení. Vybraná instalace ani vzdálenější kopie zálohy tuto podmínku nenahrazuje. Při chybě kopie, nedostatečném místě či obsazené bráně se žádná cílová data nemění. [SQLite Online Backup API](https://www.sqlite.org/backup.html)
4. **Příprava a žurnál.** Ve vlastní lokální pracovní složce s omezenými oprávněními připravit a ověřit kandidáty a manifest. Zapsat trvalý stav `Prepared` i identitu operace, původní a očekávané revize, relativní interní identifikátory dat a kopie a pořadí commitů. Žurnál používá ověřený zápis a uložení mezi přechody, s rozlišením chybějícího a poškozeného záznamu. Cíle odvodit z lokálně registrovaných adaptérů a ověřené identity kořenů. Vstupní JSON neurčuje cílové soubory.
5. **Commit po úložištích.** Nejdřív trvale zapsat záměr pro daný krok, pak publikovat kandidáta nebo provést transakci, pak výsledek znovu načíst a trvale zapsat dokončení kroku. U souborů se v recovery rozliší původní, zamýšlený a cizí stav podle revize a přítomnosti. U SQLite musí být prokazatelné, zda dílčí commit přežil i při pádu před zápisem do žurnálu. Preferovat identifikátor operace zapsaný ve stejné transakci jako data s ověřitelným otiskem zapisovaného stavu. Konkrétní realizace markeru a schopností odolného lokálního žurnálu je předmětem SPB-05/07. Úklid odvozených souborů a trezoru se odloží za commit celé obnovy. Pro běžící UI doplnit znovunačtení pod bránou nebo řízený restart bez zápisu ze starého workspace.
6. **Dokončení nebo návrat.** Po ověření všech podúložišť a jejich referencí zapsat trvalé `Committed`. Uvolnit bránu až poté, co žádná stará instance editoru nemůže uložit starou revizi. Při chybě před `Committed` přejít na `RollingBack` a vrátit prokazatelně zapsané kroky v opačném pořadí. Rollback rozlišuje i původně chybějící soubory, které lze odstranit jen při shodě s kandidátem této operace. SQLite návrat vyžaduje držení brány, ověření markeru a bezpečnou obnovu ze snapshotu nativním SQLite postupem bez živých session. Po ověření původních revizí a referencí zapsat `RolledBack`. Uživatel může zrušit operaci před publikací. Poté zrušení může vyvolat koordinovaný návrat, nikdy přerušení uprostřed rollbacku.
7. **Restart po pádu.** Start kontroluje žurnál pod bránou před načtením Shellu i modulů, plánovačem a automatickými zápisy. Pro neukončenou operaci je navržen výchozí rollback, shodné původní kroky přeskočí. Záměr zapsaný těsně před pádem rozliší podle skutečného cíle, stejně tak opakování nedokončeného rollbacku. Po `Committed` se dokončí znovunačtení a bezpečný úklid. Při cizí změně, chybě klíče, kopie nebo žurnálu se dotčené zapisovače nepovolí, podklady zůstanou pro ruční řešení a uživatel uvidí postiženou komponentu, stav a dostupný bod návratu. Recovery nesmí vyvozovat, že zmizelý žurnál znamená čistý stav, pokud manifest nebo připnutá kopie dokládají rozpracovanou operaci.

### Konflikty, cesty a referenční integrita

Nahrazení sestaví úplný podporovaný stav zvolené komponenty a ukáže, co bude ze spravované části odstraněno. Záloha s chybějící nebo neúplnou položkou, kterou nelze jednoznačně bezpečně převést, nedovolí nahrazení dotčeného obsahu. Bezpečné sloučení přidává nové identity a nemá implicitní mazání. Shodné ID a stejný sémantický obsah jsou opakovatelná operace bez změny. Shodné ID a různá data nebo odlišná ID v kolizi jednoznačného klíče vyžadují výslovný výběr. Obecné volby jsou ponechat místní, přijmout importované nebo přejmenovat či vytvořit kopii, pokud to doménové vazby dovolují. Po každé volbě se celý kandidát znovu ověří. Novější schéma aktivního úložiště ani neznámou místní část obnova nepřepíše. Schéma a vzhled konfliktu obrazu dat se posuzují po migraci payloadu v paměti.

| Komponenta | Výchozí pravidla pro konflikt |
|---|---|
| Shell | Sloučit po polích nebo funkčních skupinách. Rozdílná preference vyžaduje volbu, tvary okna se uplatňují spolu s existující kontrolou dosažitelnosti monitoru. Nastavení cílů automatických záloh je místní, jeho případný přenos vždy ukáže novou cílovou složku a výslovnou aktivaci. |
| Rozcestník | Porovnat položky a skupiny podle stabilního ID, připojit předvolby pohledu podle stejného ID skupiny, ukázat případnou kolizi názvu či cíle jako doménový konflikt. Přidělení nového ID přemapuje všechny importované reference. Platný výsledný soubor nadále patří do schématu 4. Zachovat známá a kompatibilně zpracovatelná rozšiřující data. |
| Image Converter a ostatní rodiny profilů | ID záznamu a normalizovaný název se posuzují uvnitř rodiny. Operaci s přejmenováním a novým ID rozlišit v náhledu. Výchozí a poslední aktivní volby musí ukazovat na zachovaný záznam nebo být prázdné. Výstupní a kolizní volby při změně nabídnout k výslovnému potvrzení. |
| Kalendář | V nahrazení zachovat všechna ID, přesné `sequence` a `nextSequence`. Ve sloučení zachovat místní pořadí. Nové importované záznamy přidat v jejich původním relativním pořadí za lokální posloupnost, obsazená či starší čísla přidělit z volného rozsahu a přečíslování zobrazit v náhledu. Rozdílný obsah shodného ID je konflikt a kopie vyžaduje záměrné nové ID. `nextSequence` je po sloučení alespoň maximum z obou přenesených hodnot a je vyšší než nejvyšší zachované pořadí. Přetečení ukončí plán místo ztráty pořadí. |
| XML Feed Explorer | Vstup je graf skupin, feedů, zdrojů, sémantických polí, profilů, revizí, klíčů, politik a workspace. Patří sem i pořadí a unikátní číslo revize v rámci profilu. Před transakcí i po ní ověřit celý graf, včetně referencovaných typů polí, jednotek a vazeb workspace. Importovanou rozdílnou revizi nelze přepsat pod stejným ID, kopie musí explicitně přemapovat celý potřebný graf. Potvrzená místní revize může zůstat potvrzená, pouze když se její identita i obsah zachovaly a místní důkaz je stále platný. Nové či přemapované zdroje a mapování čekají na místní přezkum. Politika může referencovat importovanou revizi, automatické použití čeká na její nové ověření. |

Přemapování je typovaná operace nad poli deklarovanými adaptérem, například nad cíli Rozcestníku, výstupní složkou Image Converteru nebo lokálními a UNC zdroji XML. Uchovává mapování starého prefixu na nový po celých segmentech, z více shod volí nejdelší a podporuje jednorázovou výjimku pro položku. Ověřuje typ cesty, kořen, zařízení, kolize a ochranu vlastních datových souborů. Stabilní ID a relativní názvy se ponechají. Přenos cesty s nedostupným nebo nepřemapovaným kořenem ukáže volbu ponechat jako neověřenou, přeskočit nebo zadat nový cíl podle modulu. Systém nepřepisuje URL plošnou náhradou textu, nepřipojuje se na síť a neprovádí akvizici z náhledu. Síťová oprávnění a případné potvrzení cest se získají v běžném modulovém toku po přenesení.

### Migrace a kompatibilita

| Data | Pravidlo návrhu |
|---|---|
| Obecně | Čtečka nejdřív rozezná schéma bez změny zdroje. Každý podporovaný krok migrace má vlastní hranice, validátor a test. Vyžaduje původní bezpečnostní kopii, získanou pod stejnou bránou ještě před prvním zápisem. Příprava, publikace a případný návrat sdílí mechanismus obnovy. Nikdy tiše nedowngradovat a výstup znovu validovat před povolením editorů. |
| Shell a Kalendář | Schéma 1 zůstává čitelné i po výměně zapisovací mechaniky, pokud se formát nemění. Zachovat UTF-8 BOM kompatibilitu při čtení, stávající validační smlouvy, výchozí hodnoty a přesný obsah poznámek. Správa plánovaných záloh má vlastní lokální konfigurační dokument. |
| Rozcestník | Zachovat běžnou kompatibilitu schématu 4 s původním EXE, včetně původního mutexu, vedlejšího rozšíření dat a zpracování možných kolizí. Případná knihovna profilů bude samostatný dokument v modulovém datovém kořeni. Vstupy bez verze a schémata starší než 4 vyžadují samostatné produktové schválení migrace. Kód `LinkStore` má po dřívějším odmítnutí staršího schématu větev pro migraci a kopii, aktivní cestou se k ní nedojde. |
| Image Converter | Číst stávající nečíslovaný JSON s dosavadní interpretací `CollisionPolicyConfigured`, výstupních režimů, pamatování stromu a náhledu. Migrační kandidát zachová použitelné volby, rozliší známou historii od neplatného a neznámého obsahu, připraví pracovní stav a případný počáteční profil podle schváleného chování. Extrakci validace provést bez tichého uložení náhradních dat. |
| XML workspace a profily | Ponechat čtení verzí 1/2 a převzít platné preference a existující profily se stabilním ID. Přesun dat do nového úložiště proběhne v jednom žurnálovaném kroku na rodinu nebo ve společné migraci. Jednoznačně označit, který formát je po úspěchu autoritativní. Stávající individuální exporty dál číst v podporovaných verzích. |
| XML katalog | Zachovat ověřenou transakční posloupnost migrací a oddělit rozpoznání verze od zápisu. U existující DB vytvořit validní místní snapshot přes SQLite API před první migrací. Zachovat `application_id`, FK kontroly, limity, způsob ověřování zdroje a práci s WAL. Protokol logické obnovy využije validátory jednotlivých domén. Testovat existující katalog v12 i migrace od reprezentativních starších a hraničních verzí, na nichž se mění data zahrnutá do RH-050. Novější nebo cizí katalog zůstane blokovaný. |

### Centrální obrazovka Shellu

Ozubené kolečko otevře plnohodnotnou pracovní plochu nastavení. Sekce Obecné, Vzhled, Moduly, Profily, Zálohování, Úložiště, Diagnostika a O aplikaci pokryjí schválené funkce podle dostupnosti konfigurace. Sekce Vzhled převezme existující tok motivu, O aplikaci použije stejná metadata jako stávající dialog a Moduly zobrazí aktuálně registrované schopnosti. Profily nabídnou přepínač komponenty a rodiny, stav konceptu a stejnou validaci jako modul. Zálohování zobrazí výběr a stav komponent, umístění a druh kopie, omezení retence, náhled a možnost vrátit se k výběru. Úložiště a Diagnostika zpřístupní stav čitelnosti, migrace, zotavení a cíl bez zobrazení citlivých hodnot. UI používá existující ovládací prvky, témata, stavový panel, navigaci a pravidla bezpečného ukončení. Místní nastavení modulů zůstávají dostupná v jejich současných pracovních tocích. [Shell UI](SHELL_UI_UX.md) · [Designový standard](MODULE_DESIGN_GUIDELINES.md)

## Implementační plán a akceptace

### Schválené doplnění pro SPB-02

Architektonické review SPB-01 proběhlo kladně. SPB-02 vyčlení úzkou knihovnu bez WinForms a zachová formáty Shellu a Kalendáře. Doménová validace a rozhodnutí o migraci zůstávají u vlastníka dat. Dokumentace popíše pořadí zámků, souběh a hranice záruk. Zápis migrace vyžaduje ověřený interní bod návratu. Přenosná JSON záloha má vlastní pozdější blok. Shell a Kalendář se ověří včetně souběhu, externích změn, poškození, prvního vytvoření a chyby zápisu. Rozsah implementace končí SPB-02 a zachovává stávající modulové API, úložiště XML a Rozcestníku i verze komponent. Po ověření následuje schválení výsledku.

### Implementace SPB-02

`RadimHub.Storage` je knihovna pro `net10.0` bez projektových a balíčkových závislostí. `DocumentFile` čte původní bajty a vrací obsahovou revizi SHA-256 nebo stav absence. Vlastníci dokumentů nadále parsují a validují svá schémata a rozhodují o chybě a výchozím stavu. Shell a Kalendář používají shodný souborový protokol se svými původními formáty schématu 1. [DocumentFile](../src/RadimHub.Storage/DocumentFile.cs) · [ShellSettingsStore](../src/RadimHub.Core/ShellSettingsStore.cs) · [CalendarStore](../src/Modules/Kalendar/Data/CalendarStore.cs)

Pořadí zámků při zápisu je zámek instance klienta, výhradní handle `<soubor>.write.lock`, dočasný soubor a případné ověřovací čtení. Každý zápis drží jediný zámek dokumentu a žádný druhý zámek dokumentu nezískává. Vedlejší soubor zůstává na disku, vlastnictví určuje otevřený handle, který OS uvolní i při ukončení procesu. Obsazený souborový zámek vede k okamžité chybě zápisu a lze to zkusit znovu. Potvrzený nesoulad revize zablokuje zápis v klientovi do dalšího úspěšného načtení. Čtení běžného dokumentu nevyžaduje souborový zámek zapisovače. Revize je obsahová, shodné bajty představují tentýž stav.

Pod výhradním handle se připraví jedinečný temp ve stejné složce, flushne se na disk a těsně před přesunem se ověří očekávaná revize. První publikace nepoužívá přepsání. Kooperující zapisovači na stejné lokální cestě nemohou oba přepsat změněný obsah z téže revize. Nekooperující proces může změnit existující cíl mezi kontrolou a nahrazením. Různé aliasy cesty, přesměrované či vzdálené kořeny, výpadek média a zotavení napříč dokumenty jsou mimo ověřené záruky SPB-02. Produkční zápisy obou klientů používají důvěryhodné lokální datové cesty.

`WriteMigration` dostane kandidáta validovaného vlastníkem schématu a očekávanou existující revizi. Pod stejným zámkem uloží přesné původní bajty pod unikátním jménem v místním adresáři pro návrat, znovu je přečte a ověří jejich otisk. Ověřená kopie zůstane otevřená pro čtení až do publikace. Selhání vytvoření či ověření kopie zastaví zápis cíle. Při chybě samotné publikace ověřená kopie zůstane zachovaná. Budoucí volající musí dodat důvěryhodnou lokální složku s omezenými oprávněními. Kopie může obsahovat citlivá data a uchovává se jako interní bod návratu. Přenosná záloha má samostatný formát a pravidla připravovaná v SPB-04. V SPB-02 žádný stávající klient migraci při načtení nespouští.

Nezávislé statické review `3ad3b3b` potvrdilo SPB-02 a doplnilo dvě hranice pro navazující integraci. Adresář bodu návratu musí určovat důvěryhodný místní kód, s kontrolou skutečného cíle, přesměrování a oprávnění. Přenosná konfigurace ho nesmí přímo určovat. Obsahová revize SHA-256 rozliší jiné bajty, při návratu k identickým bajtům neodhalí mezilehlý zápis. Protokol, který v budoucnu potřebuje doložit pořadí commitů, musí mít samostatný transakční identifikátor či generaci.

### Schválené doplnění pro SPB-03

Dodat typovaný engine rodin podle `componentId` a `profileKind` nad Storage. Pokrýt stabilní GUID, verze payloadu a modulovou validaci, CRUD a duplikaci, výchozí a poslední aktivní volbu, oddělený koncept a individuální JSON export/import s kontrolou konfliktů. Ověřit perzistenci, selhání zápisu a souběh modelových klientů a použitelnost s existujícím typem nastavení Image Converteru. Produkční UI, integrace modulů a migrace existujících profilů XML patří do SPB-07. Kalendář a Rozcestník se v tomto bloku nezapojují.

Spustit jen cílenou sadu nového enginu a sestavit ji i skutečně dotčené konzumenty. Při nezměněném Storage, Shellu a Kalendáři převzít výsledky SPB-02. Úplná regrese, UI, benchmarky, XML indexace, obrazové konverze a distribuční testy jsou mimo rozsah. Zaznamenat stav a po ověření commitnout a pushnout pracovní větev. Pak předat SHA k nezávislému review.

### Implementace SPB-03

- `RadimHub.Profiles` je knihovna `net10.0` nad Storage. Typovaná rodina registruje svou aktuální verzi payloadu a modulový validátor. Každý pár ID ukládá vlastní dokument do spravovaného modulového kořene pod `profiles/component-<id>/kind-<kind>.json`. Klíče rodin jsou ASCII a při registraci se převádějí na malá písmena. Názvy se ořezávají, normalizují do Unicode NFC a porovnávají přes `OrdinalIgnoreCase` v rámci rodiny. Schéma knihovny je 1. Smazání upraví odkazy v témže zápisu a při výběru má přednost poslední aktivní profil, poté výchozí. Tovární nastavení poskytuje modul. [ProfileFamily](../src/RadimHub.Profiles/ProfileFamily.cs) · [ProfileStore](../src/RadimHub.Profiles/ProfileStore.cs)
- Koncept vlastní editor a dostává oddělenou typovanou kopii. Stav změny vychází z porovnání JSON reprezentace payloadu bez ohledu na pořadí vlastností objektu. Výslovné uložení validuje kandidáta a ověří výchozí obsah profilu i revizi celého dokumentu. Po konfliktu revize musí klient knihovnu znovu načíst. Koncept zůstane k dispozici a i po načtení se odmítne uložit přes mezitím změněný nebo smazaný profil. Při běžné chybě zápisu se zachová soubor, uložený stav i neuložený koncept. Platí hranice obsahové revize z review SPB-02.
- Individuální export vrací UTF-8 obálku `radimhub-profile` verze 1 s ID rodiny a záznamu, názvem a verzovaným payloadem. Import ověří strukturu, rodinu, verze a modulový obsah. Běžný import ponechá stabilní GUID a odmítne kolizi. Výslovné nahrazení vyžaduje existující shodné ID a volný název pro daný záznam. Kopie dostane nové GUID a při kolizi názvu vyžaduje jiný název. Novější formáty a payloady se odmítají, migrace schémat profilů je věcí integrace. Modulový adaptér v SPB-07 určí rozsah exportovatelných polí, ošetření citlivých hodnot a napojení místního i centrálního UI.

Každý blok má vlastní ověření a předání v tomto dokumentu. Až po cíleném ověření a případné vizuální kontrole pokračuje schváleným commitem a pushem na pracovní větvi. Schválení bloku neznamená vydání komponenty. Práci na XML adaptéru v SPB-07 zahájit až po koordinaci navazujících změn SQL, profilů a životního cyklu XML s oddělenou prací druhého agenta. [Pravidla repozitáře](../AGENTS.md)

### Schválené doplnění pro SPB-04

Nezávislé statické review `511bb54` potvrdilo SPB-03. Pro používání profilů zbývají velikostní limity individuálních dokumentů, ochrana citlivých hodnot při exportu skutečných modulových profilů a vazba potvrzení nahrazení na revizi zobrazenou uživateli. SPB-04 profilový engine kvůli těmto bodům nemění.

SPB-04 dodá knihovnu bez WinForms, registr adaptérů, úplný a selektivní export, ověření obálky, ruční a plánované kopie, denní kadenci při zapnutí, retenci 10 a volitelnou externí publikaci z dokončené lokální kopie. Použije syntetické adaptéry pěti současných komponent, povolovací seznamy a dokumentované velikostní limity. Produkční adaptéry patří do SPB-07. Obnova, slučování, přemapování, obnovovací žurnál a UI do SPB-04 nepatří.

Ověřit pouze novou cílenou sadu v Release s jejími skutečnými závislostmi. Výsledky nezměněných komponent převzít. Externí selhání simulovat lokálně. Plná regrese, sestavení solution, UI, benchmarky, obrazové konverze, XML indexace, distribuce, skutečné NAS/SMB a `artifacts/current` mají vlastní rozsah mimo blok. Po ověření commitnout, pushnout a předat SHA k review.

### Implementace SPB-04

`RadimHub.Backup` je knihovna `net10.0` bez WinForms. Registr přijímá místně dodané adaptéry s unikátním ID podle `OrdinalIgnoreCase`. Výchozí výběr obsahuje všechny registrace, v modelu jde o Shell, Rozcestník, Image Converter, XML Feed Explorer a Kalendář. Výslovný výběr načte jen zadané adaptéry. Adaptér poskytuje typovaný přenositelný objekt složený z výslovně povolených polí a může doplnit doménovou validaci. Úplný vybraný rozsah se načte a ověří před založením záložního souboru. [Registr a adaptéry](../src/RadimHub.Backup/BackupRegistry.cs) · [Export](../src/RadimHub.Backup/BackupEngine.cs)

Obálka `radimhub-backup` verze 1 při zápisu použije pro tělo jednou vytvořené UTF-8 bajty. Při čtení se SHA-256 počítá přímo z rozsahu vstupu od první do poslední závorky těla. Schéma a klíče se kontrolují přesně, duplicitní klíče se odmítají i uvnitř payloadu. Každý záznam validace zachová ID, verzi a obsah a uvádí stav podporováno, neznámá komponenta nebo nepodporovaná verze obsahu. Aktuální adaptér ověřuje svou registrovanou verzi. Limity platí i pro neznámé položky. [Formát a limity](../src/RadimHub.Backup/BackupFormat.cs)

| Limit obálky 1 | Hodnota |
|---|---:|
| Celý dokument UTF-8 | 64 MiB (67 108 864 B) |
| Jeden objekt `payload` včetně vnitřních mezer | 32 MiB (33 554 432 B) |
| Komponenty v dokumentu | 1–64 |
| Hloubka JSON včetně obálky | 48 |

Ověřený lokální přenosný soubor vzniká přes unikátní temp ve stejné složce, flush a ověření shody obsahu před i po přesunu bez přepsání. Následná externí kopie používá stejné jméno ve zvolené existující složce. Její selhání ponechá lokální soubor a u plánovaného běhu vrací lokální artefakt spolu s chybou kopie. Pokud zápis na externím cíli selže kolem závěrečné publikace, vzdálený výsledek může zůstat neurčitý a dá se později ověřit podle ID a hashe. Retence se týká jen spravovaných lokálních automatických souborů. Interní bezpečnostní bod návratu zůstává samostatný mechanismus, který SPB-04 nevytváří. [Publikace souboru](../src/RadimHub.Backup/BackupFiles.cs)

Plánovač je ve výchozím stavu vypnutý a po zapnutí má 24hodinový interval podle `TimeProvider`. Při prvním spuštění bez záznamu nebo po uplynutí intervalu od posledního ověřeného lokálního úspěchu provede jeden běh, bez fronty historických termínů. Budoucí host volá kontrolu po startu a pravidelně za běhu. Výhradní `automatic.lock` serializuje běhy nad stejným lokálním adresářem i změny připnutí. Čas posledního úspěchu, ID, identita souboru, velikost, otisk celého souboru a připnutí se ukládají do `automatic-state.json` přes Storage. Zápis stavu následuje po ověření lokálního souboru a před externí kopií. [Plánování a evidence](../src/RadimHub.Backup/AutomaticBackups.cs)

Po úspěšném běhu retence ponechá 10 nejnovějších ověřených nepřipnutých kopií evidovaných v tomto adresáři. Připnuté, ruční, neevidované nebo neověřitelné soubory se do této desítky nepočítají a zůstanou zachované. Windows při ověření kandidáta nepovolí sdílený zápis a smazání. Engine ověří skutečnou cestu, identitu, velikost a otisk a případné smazání nastaví přes tentýž handle. Přesměrované soubory, pevné odkazy a soubory s neshodnou či nedostupnou identitou se vynechají. [Kontrola identity a smazání](../src/RadimHub.Backup/LocalBackupFile.cs) · [Microsoft CreateFileW](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-createfilew) · [Microsoft FILE_DISPOSITION_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_disposition_info)

Lokální evidence vyžaduje důvěryhodný adresář na pevném lokálním svazku Windows. Pád mezi publikací lokální zálohy a zapsáním evidence může zanechat platný neevidovaný soubor. Při dalším běhu zůstane chráněný před rotací a nový běh se řídí posledním uloženým časem úspěchu. Evidence a záloha nemají společný commit. SPB-08 má ověřit reálné externí cíle a přiměřenost limitů pro skutečná data. SPB-07 má pro produkční adaptéry pokrýt ochranu citlivých hodnot, konzistenci uvnitř modulů a přesnou volbu dat.

### Schválené doplnění pro SPB-05

Nezávislé statické review `14b9cfd` prošlo. Předání potvrzuje výsledek review bez samostatného seznamu připomínek. Pro obnovu se přebírají zaznamenané hranice SPB-04. Hash dokládá integritu, obálka poskytuje stav kompatibility po komponentách a plán se váže na ověřené vstupní bajty. Spravovaná přenosná kopie, lokální evidence retence a interní bod návratu mají vlastní životní cyklus.

SPB-05 dodá selektivní nahrazení a sloučení s ověřeným náhledem a potvrzením, explicitními konflikty, referencemi a lexikálním přemapováním typovaných cest. Výhradní brána drží zapisovače před kontrolou revizí, přípravou kapacity a vytvořením ověřených přesných kopií nebo dokladu absence. Trvalý žurnál rozlišuje záměr a dokončení, vrací potvrzené dílčí zápisy v opačném pořadí a při neprokazatelném stavu blokuje další zápisy. SQLite se ověří syntetickým adaptérem s Backup API a transakčním důkazem. Produkční integrace později upřednostní řízený restart.

Ověřit jen cílený Release projekt a jeho závislosti a spustit všech 18 scénářů zadání na syntetických datech v `artifacts/spb-05/`. Body pádu souboru, SQLite a rollbacku ověřit skutečným ukončením podřízeného procesu. Převzít ověření nezměněných knihoven. Produkční UI, data, build solution, plná regrese, distribuční, benchmarkové a síťové testy a `artifacts/current` jsou mimo blok. Po ověření commitnout, pushnout a předat SHA k review.

### Implementace SPB-05

`RadimHub.Restore` čte obálku přes `RadimHub.Backup`. Výběr podporovaných komponent určuje místně registrované adaptéry a jejich pořadí podle stabilního ID úložiště. Každý adaptér připraví čistě čtecí náhled a kandidáta. Otisk potvrzení sváže hash celého vstupního souboru, režim, kroky výběru, stabilní identitu úložišť, původní revize, otisky kandidátů, náhled, volby u konfliktů a přemapování. Změna původní revize znamená nový náhled. Volitelný společný model položek řeší konflikty podle stabilních ID a názvů, kontroluje odkazy po sestavení kandidáta a popíše přidání, změny, odstranění a zachování. Kopie položky přemapuje odkazy ve zpracovaném importu a sloučení bez výslovného rozhodnutí nemaže místní položky. [Plánovač](../src/RadimHub.Restore/RestorePlanner.cs) · [Pravidla pro kolekce](../src/RadimHub.Restore/RestoreGraph.cs)

Typované cesty Windows se přemapují čistě lexikálně. Přijímají pevný syntaktický kořen disku nebo UNC sdílení, odmítají přechod přes tečky, speciální zařízení a ADS. Rozhoduje nejdelší shoda po hranicích segmentů bez ohledu na velikost písmen. Kolizi lze pro dovezenou položku vyřešit potvrzenou individuální cestou. Náhled cesty neotevírá, neprovádí síťový dotaz a nedává přeneseným zdrojům místní oprávnění. Adresář úložiště i jeho identitu dodává lokální registr. [Přemapování](../src/RadimHub.Restore/PathRemapper.cs) · [Kontrakt adaptéru](../src/RadimHub.Restore/RestoreTarget.cs)

Pořadí zámků je výhradní brána `restore.lock`, poté operace úložišť ve vzestupném pořadí stabilních ID. Zámek jednotlivého dokumentu nebo SQLite transakci drží adaptér pouze po dobu operace. Rollback postupuje opačně a drží stejnou bránu. Brána serializuje i běžné spolupracující zapisovače, kteří ji musí držet po celou operaci. Obsazený zámek odkládá startovní zotavení při konfliktu sdílení nejvýše o dvě sekundy. Probíhající či blokovaná operace uzavírá celou společnou bránu. Produkční host musí zotavení spustit před editory a pracovními úlohami, zavést bránu do všech relevantních zápisů a pro první integraci upřednostnit řízený restart bez zápisu editorů se zastaralým stavem. [Brána](../src/RadimHub.Restore/RestoreGate.cs)

Po kontrole revizí, oprávnění a kapacity vznikne pod místním chráněným adresářem sada přesných kopií nebo zaznamenaných absencí. Adresář je na pevném lokálním svazku Windows NTFS s chráněným ACL pro vlastníka a systém. Kontrolují se i přesměrované a offline cesty. Host musí kořen umístit mimo synchronizaci, protože synchronizační klient může používat obyčejný lokální adresář bez příznaku přesměrování. Kopie se flushnou a ověří doménovou revizí i plným SHA-256. Až pak se pracovní složka s ověřeným `Prepared` přesune na `pending`. Neúspěšná příprava před tímto přesunem může zanechat `staging-*` bez zásahu do cílových dat. Kopie jsou interní a engine je nevystavuje přes přenosnou obálku ani externí publikaci. [Koordinátor](../src/RadimHub.Restore/RestoreCoordinator.cs)

| Stav | Trvalý důkaz a chování při zotavení |
|---|---|
| `Prepared` | `pending` obsahuje ověřené kopie a žurnál. Před prvním zápisem vznikne nezávislý ukazatel `active`. |
| `ApplyIntent`, `Applied` | Záměr se trvale uloží před zásahem. Dokončení se uloží po ověření výsledné revize. |
| `Committed` | Zapíše se až po ověření výsledných revizí všech kroků. Při restartu se dokončí archivace bez návratu dat. |
| `RollingBack`, `RollbackIntent`, `Reverted` | Zotavení nejdřív ověří kopie a stav všech kroků. Rozlišuje původní revizi, doložitelnou cílovou revizi a cizí stav. Před každým návratem zaznamená záměr a po návratu ověří původní revizi. Opakování po pádu přeskočí již obnovené kroky. |
| `RolledBack` | Ověřené původní revize nebo absence všech kroků. Ukazatel se odstraní až po přesunu `pending` do složky dokončené operace. |
| `Blocked` | Neznámý stav, chybějící kopie nebo záznam, či chyba zotavení. Zachová kopie i důkazy. Chybějící nebo poškozený žurnál s dokladem rozpracované operace brání zápisu i bez možnosti uložit stav `Blocked`. |

Žurnál má kontrolní součet, limit 1 MiB a nejvýše 128 úložišť. Kontroluje se napříč restartem a eviduje pouze identifikátory a revize, skutečné cíle dává místní registr. Syntetický SQLite adaptér používá `BackupDatabase` pro konzistentní kopii i návrat, kontroluje kopii přes `integrity_check` a ve stejné transakci jako data zapisuje ID operace. Revize SQLite zahrnuje marker i otisk měněných dat. To odliší pád po commitu před zápisem `Applied`. [Žurnál](../src/RadimHub.Restore/RestoreJournal.cs) · [SQLite v testech](../tests/RadimHub.Restore.Tests/SyntheticTargets.cs) · [SQLite Online Backup API](https://www.sqlite.org/backup.html)

Záruka míří na kooperující zapisovače a pád procesu na ověřeném místním svazku. Cizí revize zjištěná před zásahem se zachová. Nekooperující zásah mezi kontrolou a publikací, výpadek média a současná ztráta obou trvalých dokladů jsou mimo záruku. Syntetický souborový adaptér pod společnou bránou ověřuje revizi i před návratem k absenci. Produkční adaptér musí vyřešit identitu cíle a souběh s původním samostatným Rozcestníkem, SQLite musí pokrýt skutečnou množinu měněných tabulek a mezisouborové vztahy. Archiv bodů návratu a nedokončené přípravy se v tomto bloku uchovávají v soukromém kořeni. Zásady úklidu a kapacitní kvalifikace patří do integrace. Rollback už po prvním zásahu pokračuje i při zrušení uživatelem.

### Oprava SPB-05.1 po nezávislém review

Review `990cf0b` schválilo architekturu, žurnál, bezpečnostní kopie, SQLite a zotavení a vyžádalo dvě opravy v `RestoreGraph`. Při sloučení si totožná místní položka ponechá své reference. Přemapování na nové ID z `CopyIncoming` se použije na skutečně nové nebo výslovně nahrazené importované položky. Při kontrole cest se nejdřív zohlední zachované položky. V každé skupině rozhodují stabilní GUID, takže při kolizi dovezené a zachované cesty přidělí plán konflikt dovezené položce bez ohledu na pořadí vstupu. Výslovné přemapování dál podléhá kontrole jedinečnosti. [RestoreGraph](../src/RadimHub.Restore/RestoreGraph.cs)

SPB-05.1 (`624bcd0`) prošel nezávislým statickým review a SPB-05 je schválen.

### Schválené doplnění pro SPB-06

Dodat centrální pracovní plochu nastavení Shellu s reálným motivem, metadaty a zachováním otevřené práce. Správu profilů, ruční a automatické zálohy a průvodce obnovou ověřit se syntetickými adaptéry v odděleném testovacím hostu. Produkční Shell označí neintegrované části a uzavře jejich zápisové cesty. Ověřit cílené scénáře Shellu, klávesnici, běh a zrušení evidovaných úloh a vizuální stav při 100, 125, 150 a 200 %. Po ověření připravit úplný Release win-x64 v `artifacts/current/`, commitnout a odeslat SPB-06 k review. Produkční integrace, migrace a startovní zotavení patří do SPB-07.

### Implementace SPB-06

Ozubené kolečko otevře pracovní plochu nastavení v Shellu. Zpět nebo Escape se vrací k původnímu zobrazení bez zavření modulů a bez přerušení jejich úloh. Vzhled používá stávající motiv a úložiště Shellu. Seznam modulů čte skutečnou registraci a O aplikaci sdílí zdroj metadat s informačním dialogem. Profily, Zálohování, Úložiště a Diagnostika uvádějí aktuální dostupnost produkčních funkcí. [Nastavení](../src/RadimHub.Shell/UI/SettingsWorkspace.cs)

Izolovaný WinForms host testů dodává syntetické adaptéry přímo konstruktoru. Běžný start Shellu je neregistruje. Host ověřuje správu profilů přes `ProfileStore`, včetně explicitního potvrzení neuloženého konceptu, a ruční i plánovanou kopii přes existující enginy. Automatický běh v tomto hostu vyvolává tlačítko kontroly termínu s výchozí vypnutou denní politikou a retencí 10. U zálohy se odděluje výsledek místního zápisu a externí publikace. Obsah přenosného JSON a interních bodů návratu se do diagnostiky nevypisuje. [Profily](../src/RadimHub.Shell/UI/SettingsProfiles.cs) · [Zálohy](../src/RadimHub.Shell/UI/SettingsBackups.cs)

Obnova postupuje od ověření souboru přes výběr, režim a přemapování k náhledu, konfliktům a potvrzení. Změny vstupu a voleb zahodí potvrzení a před aplikací se znovu ověří hash souboru. Koordinátor dále ověří revize dotčených úložišť. Práce se eviduje v `TaskService` a čeká na skutečný návrat enginu, také při zrušení. Stav `Blocked` vypíná další zápisy v testovacím hostu. Produkční registrace zapisovačů, zabezpečení pracovních cest a řízený restart zůstávají pro SPB-07. [Průvodce](../src/RadimHub.Shell/UI/SettingsRestore.cs) · [Testovací host](../tests/RadimHub.Tests/SettingsUiTests.cs)

Uživatel 2. 12. 2026 schválil průběžné commity a pushe ověřených bloků SPB-02 až SPB-08 na větvi `feature/settings-profiles-backup`. Souhlas platí pro tuto etapu a pracovní větev. Rozsah ověření každého bloku vychází z jeho zadání a z `AGENTS.md`. Dřívější výsledky se u nezměněných částí přebírají podle pravidel repozitáře.

### Rozdělení a výsledky SPB-07

Nezávislé statické review SPB-06 schválilo commit `a9ff74d`. Každý následující blok má samostatné cílené ověření, commit a předání.

| Blok | Rozsah |
|---|---|
| SPB-07A | Společná registrace, životní cyklus zotavení a obnovy, stav úloh, lokální politika automatických záloh a evidence interních kopií. |
| SPB-07B | Produkční adaptéry Shellu, Rozcestníku a Kalendáře včetně stávajících formátů a zapisovačů. |
| SPB-07C | Produkční adaptéry a typované profily Image Converteru. |
| SPB-07D | Produkční adaptéry a profily XML Feed Exploreru, včetně transakčního výřezu a zastavení související práce. |
| SPB-07E | Složení ověřených adaptérů, aktivace produkčních funkcí, potvrzování místních cílů, plánovač a řízený restart v Shellu. |

`RadimHub.Integration` přijímá samostatné poskytovatele `IComponentDataProvider`. Registr se uzavírá před použitím a odmítá duplicitní komponenty, rodiny, cíle a identity úložišť. Registruje typované čtení a validaci nastavení, skutečné rodiny `ProfileFamily<T>`, exportní adaptéry a cíle obnovy bez konstrukce pracovního UI. `IModule` a `ModuleApi.Version` zůstávají beze změny. Povolení obnovy vyžaduje výslovnou aktivaci a úplnou registraci adaptérů. Pokrytí všech zapisovačů musí navíc potvrdit jejich integrace v blocích B až E. [Registr](../src/RadimHub.Integration/ComponentRegistry.cs)

Jediný produkční kořen obnovy je `%LOCALAPPDATA%/RadimHub/Recovery`. Vyžaduje pevný lokální NTFS, soukromé ACL pro vlastníka a systém, žádné přesměrované či offline předky a umístění mimo synchronizaci. Neaktivní Shell při čistém startu kořen nezakládá. Existující kořen ověří ještě před vytvořením úloh a modulů. Při aktivním či neověřitelném stavu zastaví start a zachová evidenci. V úplně registrovaném izolovaném hostu běží vlastní zotavení před vytvořením hostu. Výsledek `Blocked` nepustí žádný editor ani spolupracující zápis. Produkční zapisovače zatím na tuto bránu nepřešly a produkční aplikování obnovy zůstává uzavřené. [Start Shellu](../src/RadimHub.Shell/Program.cs) · [Životní cyklus](../src/RadimHub.Integration/RecoveryLifecycle.cs)

Před obnovou host vyřeší s uživatelem rozpracované koncepty. Nevyřešený koncept operaci odmítne a zůstane zachován. Host zmrazí editory a přijímání dotčených úloh, požádá o zrušení a vyčká na konec úloh i callbacků. Teprve poté získá `restore.lock`, následně zámky cílových úložišť podle ordinálního pořadí stabilních ID cílů a nakonec vnitřní zámek dokumentu nebo SQLite transakci. Při rollbacku prochází cíle v opačném pořadí. Pod bránou se nečeká na UI ani na ukončení úloh. Běžný zapisovač drží bránu od vstupu až po dokončení publikace. Po commitu zůstávají lokální zápisy a dotčené úlohy pozastavené a host může požádat o zavření bez ukládání. Odmítnuté zavření lze zopakovat. Infrastruktura druhý proces sama nespouští. Nekooperující procesy, starší EXE, fyzická ztráta média a už běžící externí editory vyžadují zvláštní koordinaci a zůstávají mimo tuto záruku.

Průvodce, diagnostika a TaskService sdílejí text skutečného výsledku. `Committed` je dokončení i po pozdním požadavku na zrušení. `RolledBack` výslovně potvrdí návrat původních dat, při vyžádaném zrušení má úloha stav zrušeno. `Blocked` značí selhání a zákaz dalších zápisů. Před vyřízením práce a callbacků zůstává operace zaneprázdněná. [Prezentace výsledku](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Evidence úloh](../src/RadimHub.Core/TaskService.cs)

Lokální konfiguraci ukládá `Shell/backup-schedule.json` s formátem 1 a obsahovou revizí. Výchozí režim je vypnutý, interval jeden den a retence 10. Konfigurace přijímá 1–365 dnů, retenci 1–100, velikost do 16 KiB, hloubku JSON 8 a počet položek podle limitu zálohovací obálky. Výchozí výběr odpovídá dostupným adaptérům. Explicitní výběr se protne s dostupnými ID a při prázdném výsledku plán zůstane vypnutý. Externí cestu lze ověřit lexikálně bez přístupu k cíli. Převzaté preference vždy odvolají místní potvrzení externí cesty, takže případná další plánovaná záloha může proběhnout pouze místně. Produkční plánovač zatím konfiguraci nepouští. [Konfigurace](../src/RadimHub.Integration/BackupScheduleStore.cs)

Inventura interních bodů návratu běží pod bránou a rozezná terminální archivy s ověřeným žurnálem, shodnou identitou, očekávanými soubory a hashi kopií. Složka `staging-*` je pouze kandidát k odbornému posouzení. Při aktivním nebo blokovaném žurnálu se žádný archiv ani staging nevyhodnotí k úklidu. Inventura nikdy nemaže. Automatickou retenci interních kopií je třeba produktově rozhodnout zvlášť, včetně zachování bodu potřebného pro podporu, citlivých dat a kapacitních limitů. [Inventura](../src/RadimHub.Restore/RecoveryArtifacts.cs)

### Schválené doplnění pro SPB-07B

Nezávislé statické review `47ec8f7` schválilo SPB-07A. Review doplnilo požadavek, aby řídicí úloha obnovy při pozastavení úloh Shellu nečekala sama na sebe a přitom nevynechala skutečné zapisovače.

SPB-07B dodá produkční poskytovatele nastavení, záloh a obnovy pro Shell, Rozcestník a Kalendář nad existující infrastrukturou, bez paralelního konfiguračního, zálohovacího či obnovovacího enginu. Registrace, čtení, plánování a zotavení fungují bez otevření UI modulů. Čtení a náhled nezakládají chybějící dokumenty, nemigrují, nespouštějí úlohy ani nepřistupují k síti. Relevantní zapisovače tří komponent přejdou pod společnou bránu se zachováním vlastní validace, ochrany revizí a pořadí zámků. Přenosný payload skládá výslovný povolovací seznam, interní kopie pro návrat drží přesný stav včetně absence dokumentu.

- **Shell:** stávající schéma, motiv, geometrie a podporované preference s kontrolou dostupnosti okna na monitoru. Sloučení po polích či skupinách s explicitními konflikty. Přenos schválené konfigurace automatických záloh bez místního potvrzení externího cíle. Řízené zavření po obnově nezapíše zastaralé nastavení.
- **Rozcestník:** umístění `%LOCALAPPDATA%/Rozcestnik/links.json`, schéma 4, stabilní ID, ikony, barvy, pořadí, pohledy a podporovaná rozšíření, existující validace a ochrana souběhu. Sloučení kontroluje identity, názvy, cíle, skupiny, pořadí a reference, kopie s novým ID přemapuje importované reference. Neznámá rozšíření se nepřenášejí bez klasifikace a místně se neztratí, jinak se nahrazení zablokuje s důvodem. Přemapování jen nad typovanými cestami, bez síťových kontrol a otevírání odkazů. Funkce z roadmapy Rozcestníku nepatří do RH-050.
- **Kalendář:** schéma a přesný obsah poznámek, pravidla nahrazení a sloučení podle tabulky konfliktů včetně přetečení čítače. Rozepsaný text se před obnovou bezpečně vyřeší a starý editor po dokončené obnově neuloží původní hodnoty. Bez nových profilů Kalendáře.
- **Hranice:** produkční obnova ani plánovač se neaktivují (SPB-07E). Image Converter a XML Feed Explorer se nemění. Interní body návratu se nemažou, retence pěti posledních bodů je jen návrh. Verze komponent se nezvyšují a nedochází k merge do `main`. Vývoj používá izolované testovací kořeny.

Rozhodnutí uživatele z 2. 12. 2026:

- SPB-07B se dělí na B1 Kalendář, B2 Shell a B3 Rozcestník se společnými integračními scénáři. Každá část má vlastní ověření, commit a push, nezávislé review proběhne nad celou SPB-07B.
- Adaptéry záloh a obnovy jsou v sestavení modulu, které smí nově odkazovat na `RadimHub.Backup` a `RadimHub.Restore`. Obě knihovny jsou bez WinForms a závisejí jen na Storage. Shell z adaptérů skládá poskytovatele. Bránu zápisu dostane modul konstruktorem jako `Func<IDisposable>`, Contracts, `IModule` ani `ModuleApi` se nemění.
- Samostatný původní Rozcestník je opuštěný a uživatel ho nepoužívá. Tím se opravuje požadavek oddílu 3 a části Rozcestník tohoto doplnění: zůstává umístění, schéma 4 a stávající mutex jako ochrana s bezpečným odmítnutím. Souběh se samostatnou aplikací, další Windows relace a chování starého EXE nejsou podporovaným scénářem a neověřují se.
- Řídicí úloha obnovy se v `TaskService` eviduje pod vyhrazeným vlastníkem mimo prostor ID komponent. Skutečné úlohy Shellu se pozastaví všechny.

Cílené scénáře předávacího zadání: Shell 1–5, Rozcestník 6–13, Kalendář 14–17 a společná integrace 18–22. Scénáře 11 a 12 se podle rozhodnutí o samostatném Rozcestníku zužují na platné schéma 4 výsledku a bezpečné odmítnutí obsazeného mutexu v samostatném procesu. Z regresí se opakují jen přímo dotčené testy `ShellSettingsStore`, `CalendarStore` a `CalendarBook`, `LinkStore` a integrace Rozcestníku a lifecycle s `TaskService` v rozsahu změněných zapisovačů. Sestavují se jen cílené projekty a jejich závislosti v Release. UI změny projdou cílenou vizuální kontrolou v obou motivech. Bez nové uživatelsky ověřitelné funkce se `artifacts/current` nepřepisuje.

### Implementace SPB-07B

**B1 Kalendář.** `DocumentRestoreTarget` je nový produkční cíl obnovy pro dokument publikovaný přes `DocumentFile`. Revize je SHA-256 bajtů nebo stav absence. Náhled a čtení nezakládají složku ani soubor. Před publikací i návratem cíl ověří očekávanou revizi a validaci vlastníka. Bezpečnostní kopie obsahuje přesné bajty a původně chybějící dokument se při návratu odstraní jen při shodě s kandidátem. Existující cesty enginu obnovy se nemění. [Cíl obnovy](../src/RadimHub.Restore/DocumentRestoreTarget.cs)

`CalendarTransfer` exportuje payload verze 1 s výslovně vybranými poli `nextSequence` a poznámkami `id`, `sequence`, `text`, `from`, `to` a `kind`. Chybějící soubor je prázdný kalendář. Poškozený nebo neznámý místní dokument export i náhled odmítne a zůstane beze změny. Nahrazení publikuje dokument zálohy se shodnými ID, pořadím a `nextSequence`. Sloučení nic nemaže. Shodné ID se shodným obsahem se nemění, rozdílný obsah je konflikt s volbou ponechat místní, převzít obsah při zachování místního pořadí nebo kopie s novým nepoužitým ID. Nové záznamy se přidají v původním relativním pořadí za místní posloupnost. Obsazená či starší pořadí dostanou nejbližší volné číslo a náhled uvádí `pořadí X → Y`. Výsledné `nextSequence` je maximum z místního konce, nového konce a hodnoty zálohy. Přetečení plán odmítne. [Přenos Kalendáře](../src/Modules/Kalendar/Data/CalendarTransfer.cs)

`CalendarStore` volitelně získává společnou bránu před svým zámkem. Obsazená brána odmítne jen aktuální zápis bez trvalé blokace. `KalendarModule.TryFreezeForRestore` na UI vlákně odmítne obnovu, pokud editor obsahuje neprázdný text, který pak zůstane beze změny. Jinak zavře prázdný editor a zablokuje otevření editoru i všechny změny. Uvolnění po neprovedené obnově zápis vrátí, po dokončené obnově zůstává zámek až do zavření bez ukládání. Starý editor navíc zastaví kontrola revize dokumentu. Produkční Shell zatím vytváří Kalendář bez brány, zapojení patří do SPB-07E. [Úložiště](../src/Modules/Kalendar/Data/CalendarStore.cs) · [Modul](../src/Modules/Kalendar/KalendarModule.cs) · [Testy](../tests/RadimHub.Kalendar.Tests/TransferTests.cs)

Ověření B1: Release build Kalendáře, jeho testů, `RadimHub.Tests` se Shellem a `RadimHub.Restore.Tests` proběhl bez chyb a varování. Nová sada `RadimHub.Kalendar.Tests --restore` prošla 11/11: sedm datových scénářů (14, 15, 17 a části 19 a 21 pro Kalendář), tři scénáře skutečného editoru (16 a 17) a snímky. Regrese datové sady Kalendáře 25/25 se opakovala kvůli změně `CalendarStore.Save` a `CalendarBook.Commit`. UI sada Kalendáře se neopakovala, protože `OpenNew` a `OpenEdit` mají jen novou podmínku zmrazení a jejich cesty pokrývají nové UI scénáře. Testy obnovy se jen sestavily, nový soubor nemění existující cesty. Snímky odmítnutého konceptu a zmrazeného stavu v obou motivech jsou lokálně v `artifacts/spb-07b/screenshots/`. Nápovědu „+ Přidat poznámku“, která ve zmrazeném stavu zůstávala vidět, odstranil B2.

Průběžné nezávislé statické review B1 (`145f4f2`) prošlo s připomínkami pro B2. Před širším využitím `DocumentRestoreTarget` doplnit společnou ochranu cílových úložišť, jejich nadřazených složek a zámkového souboru před přesměrovanými cestami, reparse points a nepodporovanými svazky, se zachováním čtecího náhledu bez vytváření dokumentů a s cílenými regresními testy. Ve zmrazeném Kalendáři skrýt nabídku přidání poznámky. V B2 evidovat řídicí úlohu obnovy mimo prostor ID komponent.

**B2 Shell.** `LocalStoragePath` je společná čtecí ochrana živých místních úložišť. Přijme jen plně kvalifikovanou cestu na pevném místním disku s písmenem jednotky, která není aliasem SUBST. Odmítne UNC a zařízení lexikálně bez přístupu k síti. Na dokumentu, jeho zámkovém souboru a všech existujících nadřazených složkách odmítne reparse points a offline položky. Chybějící položky nezakládá. Používá ji každá operace `DocumentRestoreTarget` i `BackupScheduleStore`, jehož dřívější vlastní kontrola se tím sjednotila a rozšířila o SUBST. [Ochrana cest](../src/RadimHub.Restore/LocalStoragePath.cs)

`ShellComponentProvider` registruje nastavení `ShellSettings`, zálohu a dva cíle obnovy bez konstrukce UI. Payload verze 1 obsahuje jen povolené skupiny: motiv, geometrii okna a přenosnou konfiguraci automatických záloh (zapnutí, interval, retence, externí složka a výběr komponent). Místní potvrzení externího cíle se nepřenáší a převzetí konfigurace ho vždy odvolá. Externí složka je typovaná cesta a podléhá přemapování. `shell.settings` zapisuje přesný formát schématu 1 přes `ShellSettingsStore.Serialize`, `shell.backup-schedule` lokální formát 1 přes kodek `BackupScheduleStore`. Nahrazení převezme všechny skupiny. Sloučení posuzuje skupiny Vzhled, Okno a Automatické zálohy samostatně, shodu ponechá a rozdíl je explicitní konflikt s volbou ponechat místní nebo převzít. Chybějící místní dokument skupinu bez konfliktu doplní. Dosažitelnost okna dál kontroluje start Shellu. [Poskytovatel Shellu](../src/RadimHub.Integration/ShellComponent.cs)

`ShellSettingsStore` a `BackupScheduleStore` volitelně získávají společnou bránu před zámkem dokumentu. `ShellSettingsStore.Retire` vyřadí instanci po dokončené obnově, takže řízené zavření nezapíše ani nehlásí staré hodnoty. Bez vyřazení zastaví zastaralý zápis kontrola revize a `MainForm` zobrazí jen skutečnou chybu. Řídicí úloha obnovy průvodce běží pod vlastníkem `RecoveryLifecycle.ControlOwnerId` (`restore:control`), který registr komponent jako ID nepřijme. Pozastavení komponenty Shell proto zruší a vyčká skutečné úlohy Shellu, ale nikoli řídicí úlohu. Produkční zapojení brány, `Retire` a aktivace obnovy patří do SPB-07E. [Lifecycle](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Úložiště Shellu](../src/RadimHub.Core/ShellSettingsStore.cs) · [Testy](../tests/RadimHub.Tests/ShellComponentTests.cs)

Ověření B2: Release build `RadimHub.Tests`, `RadimHub.Kalendar.Tests` a `RadimHub.Restore.Tests` proběhl bez chyb a varování. Nová sada `RadimHub.Tests --settings-shell` prošla 6/6: scénáře Shellu 1–5, blokování obou zapisovačů bránou a regrese ochrany cest (junction v nadřazené složce, junction místo zámkového souboru, offline dokument, UNC a cesta s prefixem `\\?\` bez čekání na síť a dočasná jednotka SUBST odstraněná po testu). Předem vybrané regrese: šest testů `ShellSettingsStore` z výchozí sady (filtr zachytil i sedmý test se shodným začátkem názvu, celkem 7/7) kvůli změně úložiště, `--settings-integration` 10/10 kvůli `BackupScheduleStore`, `SettingsWork` a lifecycle, dva scénáře průvodce obnovou SPB-06 2/2 kvůli novému vlastníkovi úlohy, tři scénáře Shellu s motivem a zavřením s Kalendářem 3/3 kvůli `MainForm` a Kalendář `--restore` 11/11 kvůli `DayRow`. Testy obnovy se jen sestavily, `RestoreGate` ani stávající cesty enginu se nezměnily. Snímky zmrazeného Kalendáře bez nabídky přidání v obou motivech jsou v `artifacts/spb-07b/screenshots-b2/`. Viditelné UI Shellu se nemění.

Průběžné nezávislé statické review B2 (`bbea5a7`) schválilo pokračování B3 s poznámkami. Stejnou ochranu místních cest používá i export Kalendáře, nejen jeho obnova (doplněno v B3). SPB-07E zajistí konzistentní snapshot obou dokumentů Shellu při zálohování, dnes se `settings.json` a `backup-schedule.json` čtou samostatně. Známé omezení pevných odkazů a nekooperujících procesů se eviduje pro finální bezpečnostní kvalifikaci SPB-08.

**B3 Rozcestník.** `RozcestnikTransfer` v sestavení modulu exportuje payload verze 1 z výslovného povolovacího seznamu schématu 4: řazení, výchozí pohled a pohled „Vše“, skupiny s ID, názvem, ikonou a pohledem a odkazy s ID, názvem, cílem, skupinou, ikonou a barvou v uloženém pořadí. Čtení používá novou striktní čtečku `LinkStore.ParseCurrent` se stejnými kontrolami schématu, struktury a modelu jako běžné načtení. Nezakládá soubor, nevytváří corrupt kopii ani nemigruje a chybějící dokument je prázdný Rozcestník. Starší, novější, poškozená nebo neplatná data export i náhled odmítnou beze změny. Duplicitní ID odkazů odmítnou, protože přenos podle ID by nebyl jednoznačný. Kandidát se normalizuje a serializuje stejně jako běžné uložení, výsledek je platné schéma 4 čitelné původním `LinkStore`. [Přenos Rozcestníku](../src/Modules/Rozcestnik/Rozcestnik.Module/RozcestnikTransfer.cs)

Neklasifikovaná rozšiřující pole se nepřenášejí. Sloučení je u místních položek, skupin, pohledů, nastavení i kořene zachová, včetně položek aktualizovaných volbou převzetí. Nahrazení je zachová u položek a skupin se stejným ID a odmítne se konfliktem s důvodem, pokud by odstranilo položku, skupinu nebo pohled s takovými daty. Odkaz s přihlašovacími údaji nebo s hodnotou citlivého parametru dotazu či fragmentu (token, klíč, heslo, podpis, session a podobně) se exportuje jen začerněný s příznakem `targetRedacted`. Při obnově na tatáž místní data se začerněný cíl rozpozná a místní plný cíl zůstane. Jinde vznikne viditelně označený zástupný odkaz k ručnímu doplnění. Text náhledu citlivé hodnoty nezobrazuje ani u místních cílů. Přemapování platí jen pro absolutní cesty Windows, adresy URL, příkazy a relativní cíle se nemění. Plán nepřistupuje k síti ani k cílům odkazů a nespouští odvození ikon ze souborového systému.

Nahrazení převezme skupiny, odkazy, pořadí, pohledy a řazení zálohy. Sloučení nic nemaže, zachová místní pořadí a nové položky přidá v pořadí zálohy. Identita se posuzuje podle ID bez ohledu na velikost písmen. Konflikty mají stabilní klíče `GroupKey`/`LinkKey` odvozené z textových ID a pevný klíč `Preferences`. Rozdílná data stejného ID nabízejí ponechat místní, převzít (známá pole se nahradí, místní rozšíření a pozice zůstanou) nebo kopii s novým ID. Kopie skupiny přemapuje importované odkazy i pohled, sloučení do místní skupiny stejného názvu přesměruje importované odkazy. Kolize názvu skupiny a názvu odkazu ve skupině nabízí přejmenování, kolize cíle typovanou náhradní cestu nebo vědomé ponechání duplicity. Odkazy skupiny s otevřeným konfliktem se vyhodnotí až po jejím rozhodnutí. Rozdíl řazení a výchozích pohledů je samostatný konflikt.

Cíl obnovy `rozcestnik.links` skládá `DocumentRestoreTarget` s ochranou cest a zámkem instance `RozcestnikLease`. Otevřený modul tohoto procesu musí být zmrazen přes `RozcestnikModule.TryFreezeForRestore`. Bez otevřeného modulu drží cíl během preflightu, publikace a návratu tentýž pojmenovaný mutex na vlastním vlákně. Obsazený mutex samostatného procesu se odmítne bez čekání ještě před přípravou bodu návratu. `LinkStore` získá společnou bránu před kontrolou otisku a publikací, obsazená brána a zmrazení odmítnou jen aktuální uložení a Form1 vrátí model jako u jiných chyb zápisu. Starý editor po dokončené obnově zastaví existující kontrola otisku. Úpravy Rozcestníku probíhají v modálních dialozích, které blokují Shell, proto zmrazení nepotřebuje řešit koncept. Viditelné UI se nemění, nový je jen text v existující chybové hlášce uložení. Produkční zapojení brány a zmrazení patří do SPB-07E. [Modul](../src/Modules/Rozcestnik/Rozcestnik.Module/RozcestnikModule.cs) · [Zámek](../src/Modules/Rozcestnik/Rozcestnik.Module/RozcestnikLease.cs) · [Úložiště](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/LinkStore.cs)

**Společná integrace.** `HubComponents.Providers` v Shellu skládá poskytovatele Shellu, Rozcestníku a Kalendáře z adaptérů jejich sestavení, `HubComponents.Required` je jejich povinná sada. Konstrukce nic nečte a nevytváří UI modulů, cesta k Rozcestníku je v produkci původní a v testech izolovaná. `CalendarTransfer.Read` nově odmítá přesměrovaná a nepodporovaná umístění stejně jako obnova. [Skládání poskytovatelů](../src/RadimHub.Shell/HubComponents.cs) · [Testy](../tests/RadimHub.Tests/RozcestnikTransferTests.cs)

Ověření B3: Release build `RadimHub.Tests` (včetně Shellu a všech modulů) a `RadimHub.Kalendar.Tests` bez chyb a varování. Nová sada `RadimHub.Tests --settings-rozcestnik` prošla 14/14: Rozcestník 6+11, 7, 8, 9, 10, 12 a 13, otevřený modul (odmítnutí bez zmrazení, zmrazení, zastaralý editor), ochrana cest exportu Kalendáře a Rozcestníku (junction) a společné scénáře 18–22. Rollback scénáře 22 vyvolává skutečně držený zámek dokumentu `shell.settings`, který se aplikuje poslední, a ověřuje návrat tří skutečných adaptérů včetně odstranění původně chybějícího kalendáře. Předem vybrané regrese kvůli změně `LinkStore`, konstruktoru a životního cyklu modulu a exportu Kalendáře: `UpstreamStoreRegressionTests` 19/19, `GroupPreferencesRegressionTests` 4/4, `RozcestnikIntegrationTests` 5/5 a test verzí modulů 1/1 (celkem 29/29), UI integrace Rozcestníku 1/1 a Kalendář `--restore` 10/10 bez snímků. Testy obnovy a Shellu se neopakovaly, `RadimHub.Restore` ani existující cesty Shellu se nezměnily, `ShellComponentTests` jen zpřístupnil pomocnou metodu. Vizuální kontrola se neprováděla, protože se viditelné UI nemění. Po testech nezůstaly dočasné kořeny ani jednotky SUBST.

**Schválené doplnění B3.1 (2. 12. 2026).** Nezávislé review B3 (`235a20f`) přijalo architekturu, společný rollback i rozsah testů a vyžádalo opravný blok ochrany citlivých odkazů. Rozhodnutí uživatele:

- Přenositelnost cíle se určuje konzervativně povolovacím seznamem. Beze změny se přenese jen cíl bez přihlašovacích údajů a fragmentu, s parametry dotazu jen z krátkého seznamu neškodných názvů s krátkými hodnotami a bez úseků cesty připomínajících token. Ostatní, včetně vlastních schémat, se zakryje, podezřelý úsek cesty zakryje cestu od svého místa. Některé neškodné odkazy proto skončí neúplné.
- Import uplatní stejnou politiku. Nezakrytý nepřípustný cíl nebo rozpor příznaku a značky zakrytí odmítne celou komponentu Rozcestník s důvodem. Payload zůstává ve verzi 1, produkční export zatím neexistuje.
- Neúplný odkaz nese trvalé rozšiřující pole schématu 4 `incompleteTarget`. Obnova ho nastaví u zástupného cíle a odstraní u plného. Rozcestník takový odkaz nespustí a nabídne úpravu, změna cíle označení zruší, kopie cesty obsahuje jen zakrytý cíl a export ho vždy pošle zakrytý. Karta odkaz viditelně označí výstražnou barvou na řádku cesty, v kompaktním zobrazení značkou u názvu, s vysvětlením v tooltipu, bez nových ovládacích prvků. Změna UI projde vizuální kontrolou ve třech zobrazeních, v obou motivech a v malém okně.
- Náhled určuje druh změny porovnáním modelových hodnot a teprve potom sestaví zakrytý popis.
- Pro SPB-07E se eviduje, že průvodce musí nabízet doménově povolené volby konfliktů (u Rozcestníku například ponechání místní položky nebo obou cílů při kolizi cíle a popis sloučení do místní skupiny), ideálně podle seznamu vráceného cílem obnovy.
- Opakují se jen dotčené scénáře a regrese změněných cest, ostatní výsledky B3 se přebírají. Verze se nemění.

**B3.1 Ochrana neúplných odkazů.** `RozcestnikTransfer.Redact` nahrazuje heuristiku podezřelých názvů povolovacím seznamem. Cesty Windows, UNC a příkazy zůstávají. U adresy URI včetně vlastních schémat se přihlašovací údaje nahradí značkou `__ODSTRANENO__` před `@`, každý fragment značkou a parametr mimo seznam `q`, `query`, `search`, `s`, `lang`, `hl`, `locale`, `page`, `tab`, `view`, `sort`, `order` nebo s dlouhou či neprůhlednou hodnotou dostane značku místo hodnoty. Úsek cesty připomínající token (JWT, dlouhý hex, směs velkých a malých písmen s číslicemi, délka od 32 znaků s číslicí nebo zakončení `=`) zakryje cestu od svého místa. Výsledek je idempotentní a příznak zakrytí odpovídá přítomnosti značky. `Decode` stejnou politiku vyžaduje při importu: nezakrytý nepřípustný cíl i rozpor příznaku a značky odmítnou komponentu s důvodem, který tajnou hodnotu neopakuje. [Přenos Rozcestníku](../src/Modules/Rozcestnik/Rozcestnik.Module/RozcestnikTransfer.cs)

Neúplný odkaz nese rozšiřující pole `incompleteTarget: true` (`LinkItem.IncompleteTarget`). Jde o klasifikované rozšíření RadimHubu. Obnova ho nastaví u zástupného cíle a odstraní u plného, a to i v nahrazení, které jinak místní rozšíření ponechává. Samotné toto pole nahrazení neblokuje. Export označený odkaz vždy pošle zakrytý, bez značky v cíli jako samotnou značku. `CreateEditedCopy` pole odstraní, jen když se změní cíl. Rozcestník označený odkaz nespustí, hláška nabídne úpravu položky. Kopie cesty obsahuje uložený zakrytý cíl. Karta v dlaždicích a seznamu ukazuje na řádku cesty „Neúplný odkaz · doplňte cíl“ barvou `Danger`, kompaktní karta značku „· neúplný“ za názvem. Tooltip vysvětluje důvod a ukazuje zakrytý cíl, přístupný název obsahuje „neúplný odkaz“. Náhled určuje druh změny porovnáním modelových záznamů včetně označení a zakrytý popis sestaví až potom. [Model](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/LinkData.cs) · [Karta](../src/Modules/Rozcestnik/Rozcestnik.Module/Legacy/ItemCard.cs) · [Testy](../tests/RadimHub.Tests/RozcestnikIncompleteTests.cs)

Ověření B3.1: Release build `RadimHub.Tests` bez chyb a varování. Nová sada `RadimHub.Tests --settings-rozcestnik-b31` prošla 5/5: 20 případů klasifikace včetně idempotence, šest odmítnutí importu, trvalé označení, náhled podle hodnot a UI karet s blokací spuštění přes testovací vstup bez skutečného spuštění. Kvůli změně plánovače se opakovala celá `--settings-rozcestnik` 14/14. Předem vybrané regrese kvůli `LinkItem`, `CreateEditedCopy`, `OpenItem` a vykreslení karet: úložiště, skupiny a integrace Rozcestníku 29/29, karty Rozcestníku 3/3, test zobrazení Tiles/List/Condensed 1/1 a UI integrace 1/1. Kalendář, Shell a engine obnovy se nezměnily a neopakovaly se. Vizuální kontrola tří zobrazení v obou motivech a seznamu v malém okně proběhla nad snímky v `artifacts/spb-07b/screenshots-b31/`. Označení je čitelné a rozložení karet se nemění. Ořez panelu nástrojů v okně 640 px odpovídá dřívějšímu chování modulu.

Nezávislé review B3.1 (`84f9605`) považuje všechny čtyři připomínky za vyřešené. Uživatel 2. 12. 2026 uzavřel celou SPB-07B. Omezení heuristického rozpoznávání citlivých adres zůstává evidované pro bezpečnostní kvalifikaci SPB-08.

### Schválené doplnění pro SPB-07C

Zadání uživatele z 2. 12. 2026 pro Image Converter:

- Převést stávající nečíslované nastavení do společného bezpečného úložiště a zachovat všechny konverzní parametry, výstupní nastavení a preference rozhraní. Pozor na kompatibilitu `ImageBatchSettings`, `CollisionPolicyConfigured` a `PreviewLayout`.
- Typovaná rodina pracovních profilů nad `RadimHub.Profiles`, jediné úložiště profilů pro modulové i centrální nastavení. Výchozí profil vznikne z dosavadního uživatelského nastavení bez ztráty hodnot. Před migrací vznikne přesná bezpečnostní kopie.
- Přenos nastavení a profilů globální zálohou, bezpečné nahrazení, sloučení, přemapování výstupních cest a řešení konfliktů. Zapisovače chrání společná brána obnovy. Pracovní koncept a neměnné nastavení právě běžící konverze se zachovají.
- Záloha nezahrnuje vstupní soubory, obrázky, náhledy, cache ani historii zpracování. Konverzní engine ani nové funkce z roadmapy se nemění. Produkční globální obnova a plánovač zůstávají vypnuté do SPB-07E.
- Testy cílí na migraci, profily, perzistenci, obnovu, souběh a ovlivněné UI. Nezměněné obrazové konverze a benchmarky se neopakují. Po dokončení následuje společná kontrola výsledku před XML Feed Explorerem.

Schválený návrh (2. 12. 2026):

- **Úložiště.** Nový verzovaný dokument `Modules\ImageConverter\workspace.json` přes `DocumentFile` s kontrolou revize a volitelnou bránou obnovy nese pracovní nastavení a rozložení náhledu. Profily jsou v jediné knihovně `profiles\component-imageconverter\kind-conversion.json`. Shell vytvoří jednu službu profilů a předá ji modulu i centrálnímu nastavení.
- **Migrace.** Jednorázově při prvním otevření modulu: ověřená přesná kopie starého souboru do `migration\`, interpretace podle dosavadních pravidel včetně `CollisionPolicyConfigured` a samostatně platných částí, profil „Výchozí“ jako výchozí i aktivní se shodnými hodnotami a pracovní nastavení bez neuložených změn. Starý soubor zůstane nedotčený pro starší sestavení, po migraci je autoritativní nový dokument. Neplatný nebo neznámý starý soubor se nepřepíše, modul poběží s výchozími hodnotami a ukáže umístění kopie.
- **Profil.** Vlastní typ verze 1 s výslovným seznamem polí, nikoliv přímo `ImageBatchSettings`. Obsahuje konverzi včetně polí bez ovládacího prvku a výstup (režim, složka, podsložka, zachování stromu a kolize). Parametry dávky enginu zůstávají v pracovním nastavení beze změny. Validace se sjednotí do jedné funkce pro načtení, profily i obnovu. Test hlídá, že každé pole `ImageBatchSettings` a `ImageConversionOptions` je zařazené nebo výslovně vyloučené.
- **UI modulu.** Výběr profilu v postranním panelu, značka neuložených změn a akce Uložit do profilu, Uložit jako nový a Zahodit změny. Pracovní nastavení se ukládá automaticky jako dosud, profil jen výslovně. Přepnutí s neuloženými změnami nabídne uložit, zahodit nebo zůstat. Během dávky je přepínání zablokované a běžící konverze drží svůj snapshot.
- **Záloha a obnova.** Payload verze 1 z povolovacího seznamu: pracovní nastavení, rozložení náhledu, profily, výchozí a poslední aktivní profil. Dva cíle `imageconverter.workspace` a `imageconverter.profiles` přes `DocumentRestoreTarget`. Sloučení porovná profily podle ID a názvu s volbami ponechat místní, převzít, kopie nebo přejmenovat. Pracovní nastavení, rozložení a výběr profilů jsou samostatné skupiny konfliktů. Výstupní složky podléhají přemapování. `ProfileStore` dostane volitelnou bránu a veřejný kodek knihovny jako čistě přidané API.
- **Rozhodnutí uživatele.** (1) Profil obsahuje konverzi i výstup. (2) Centrální správa profilů Image Converteru se v produkci zapne už v SPB-07C, protože pracuje jen s místními daty. (3) Obnova se při běžící dávce nebo otevřeném rozšířeném nastavení odmítne s výzvou dokončit nebo zrušit práci. (4) Nová instalace bez starého souboru vytvoří profil „Výchozí“ s továrními hodnotami až při prvním uložení.
- **Bloky.** C1 datová vrstva a migrace bez viditelné změny UI. C2 profily v modulu s vizuální kontrolou. C3 záloha, obnova, registrace v `HubComponents` a centrální správa profilů. Každý blok má vlastní cílené ověření, commit a push. Verze se nezvyšují a nedochází k merge do `main`.

Doplnění po review C1 (2. 12. 2026):

- Migrační kopie a všechny další migrační zápisy respektují společnou bránu obnovy bez vnořeného získávání stejného zámku.
- Přerušení prvního uložení mezi vytvořením `workspace.json` a založením výchozího profilu se po restartu bezpečně dokončí. Profil, který uživatel později úmyslně smazal, se znovu nevytvoří.
- Nové konfigurační a profilové úložiště i migrační kopie používají společnou ochranu `LocalStoragePath`.
- Rozsah C2: výběr profilu, indikace neuložených změn, Uložit, Uložit jako nový a Zahodit. Automatické ukládání pracovního konceptu zůstává oddělené od výslovného uložení profilu. Přepnutí s neuloženými změnami nabídne uložit, zahodit nebo zůstat. Běžící konverze drží neměnný snapshot. Cílené testy a vizuální kontrola v obou motivech.

Doplnění po review C2 (3. 12. 2026). Inicializace pořadím zápisů je schválená bez složitějšího mechanismu. Před C3:

- `ReentrantWriterGate` výslovně ošetří uvolnění zápůjčky z jiného vlákna a dokumentace uvede, že se zápůjčka nesmí držet přes `await`.
- Nečitelná knihovna profilů má jednotné chování. Žádná větev nesmí dokončit inicializaci bez výchozího profilu.
- Pracovní koncept a `LastActiveId` zůstanou konzistentní i při přerušeném přepnutí profilu. Po restartu se koncept nesmí přiřadit nesprávnému profilu.

Rozsah C3:

- produkční poskytovatel Image Converteru,
- jedna sdílená instance knihovny profilů pro modulové i centrální rozhraní a společná reentrantní brána zápisů,
- přenos pracovního nastavení, knihovny profilů a preferencí výběru v globální záloze,
- selektivní nahrazení a sloučení s explicitním řešením konfliktů,
- přemapování výstupních cest v nastavení i profilech,
- zachování neuloženého konceptu a bezpečné zmrazení modulu při obnově,
- ochrana před zastaralým zápisem po obnově.

Migrační kopie, vstupní soubory, obrázky, náhledy, cache a historie dávky do přenosné zálohy nepatří. Známé selhání XML testu F1.1 se eviduje a vyřeší při práci na XML, C3 se kvůli němu nerozšiřuje. Po C3 se SPB-07C společně uzavře. Před SPB-07D je potřeba koordinovat druhou pracovní větev s úpravami XML Feed Exploreru.

### Implementace SPB-07C

**C1 Datová vrstva a migrace.** `ConverterProfile` je payload verze 1 rodiny `imageconverter/conversion` i pracovního konceptu. Obsahuje výslovně vyjmenovaná pole konverze (formát, kvalita, komprese TIFF a PNG, bezztrátový WebP, progresivní JPEG, rychlost AVIF, barvy GIF, pozadí JPEG, rozměry, ořez, metadata a GPS) a výstupu (režim, složka, podsložka, zachování stromu, kolize). Volby se ukládají názvem. Parametry dávky enginu (`Workers`, `QueueCapacity`, `MaxSources`, `ValidateBeforeProcessing`) drží pracovní dokument beze změny, do profilu nepatří a modul je dál nepoužívá. `ConverterRules.Classified` vyjmenovává všechna pole `ImageBatchSettings`, `ImageConversionOptions`, `ImageResizeOptions` a `WhiteBorderTrimOptions`. Test selže u každého nového nezařazeného pole. [Profil a pravidla](../src/Modules/ImageConverter/ImageConverter.Module/ConverterProfile.cs)

Validace je jedna pro načtení, profily i budoucí obnovu: známé volby, rozsahy ovládacích prvků a `ImageProcessor.ValidateOptions`. Profil navíc vyžaduje platný název podsložky, koncept smí obsahovat rozepsaný. `ConverterRules.Effective` vyjadřuje hodnoty, které panel nastavení po obnovení skutečně drží, a test ji porovnává s panelem v kombinacích režimů, výstupů, formátů, barev a podsložek. Panel nově zachovává konverzní volby bez ovládacího prvku. Progresivní JPEG platí jen pro JPEG, protože jinou kombinaci engine odmítá. Dřív se tyto hodnoty při prvním uložení vracely na výchozí. Aplikace je sama nikdy neměnila, takže se to projeví jen u ručně upraveného souboru.

`ConverterSettingsStore` ukládá `workspace.json` (formát `radimhub-imageconverter-workspace` verze 1) přes `DocumentFile` s kontrolou revize a volitelnou bránou obnovy. Zapisuje jen při změně proti uloženému stavu. Poškozený, neznámý, novější nebo cizím programem změněný dokument zablokuje zápis s důvodem ve stavovém řádku a modul pracuje s výchozími hodnotami. Obsazená brána odmítne jen aktuální zápis. Body automatického ukládání se nemění: OK v rozšířeném nastavení a ukončení modulu. [Úložiště](../src/Modules/ImageConverter/ImageConverter.Module/ConverterSettingsStore.cs)

Migrace proběhne při prvním otevření modulu, když chybí `workspace.json` a existuje `image-converter-settings.json`. Starý soubor se čte dosavadními pravidly: `Skip` bez `CollisionPolicyConfigured` znamená `Overwrite` a hodnoty mimo rozsah ovládacích prvků nebo neplatné pro engine nastavení odmítnou. Neplatný název podsložky se nahradí „Converted“. Nastavení a rozložení náhledu se nově převezmou nezávisle, chybné rozložení už nevrací výchozí nastavení. Postup:

1. Přesná kopie do `migration\image-converter-settings.<SHA-256>.pre-migration.json`, ověřená zpětným čtením.
2. Profil „Výchozí“ se stejnými hodnotami jako koncept, nastavený jako výchozí a aktivní, pokud tyto volby ještě nejsou obsazené.
3. Vytvoření `workspace.json` bez přepsání existujícího souboru.

Každý krok lze opakovat: kopie se pozná podle otisku a profil se shodným obsahem se znovu použije. Obsazený název dostane číslo („Výchozí 2“). Starý soubor zůstává beze změny pro starší sestavení. Neplatný starý soubor vede k továrním hodnotám, továrnímu profilu a hlášce s cestou ke kopii. Nečitelná knihovna profilů migraci nezastaví, zůstane beze změny a hláška ji uvede. Při obsazené bráně nebo chybě zápisu se zapíše nejvýš kopie a migrace proběhne při dalším otevření. Nová instalace nic nezapisuje do prvního uložení, které vytvoří i tovární profil „Výchozí“.

`ProfileStore` přijímá volitelnou bránu obnovy. Bere ji před vlastním zámkem u všech zápisů: vytvoření, přejmenování, duplikace, smazání, výběr, import a uložení konceptu. Bez brány se chování nemění. `ImageConverterModule(Func<IDisposable>)` předá bránu úložišti nastavení i knihovně profilů. Produkční Shell ji zatím nepředává, zapojení patří do SPB-07E. Viditelné UI se v C1 nemění, nové jsou jen texty hlášek ve stávajícím stavovém řádku.

Ověření C1: Release build `RadimHub.Tests` (včetně Shellu a modulů), `RadimHub.Profiles.Tests` a `RadimHub.ImageBatch.Tests` proběhl bez chyb a varování. Nová sada `RadimHub.Tests --settings-imageconverter` prošla 10/10:

- klasifikace polí a round-trip profilu i dokumentu,
- shoda normalizace s panelem,
- čtení starého formátu včetně BOM, `CollisionPolicyConfigured` a nezávislých částí,
- migrace s přesnou kopií a nezměněným originálem,
- opakovaná a přerušená migrace,
- neplatný starý soubor a nečitelná knihovna,
- nová instalace,
- blokace poškozeného, novějšího, neznámého, duplicitního a cizím programem změněného či smazaného dokumentu a souběh prvního zápisu,
- brána u nastavení, profilů a migrace,
- skutečný modul s migrací, automatickým uložením bez změny profilu, opětovným otevřením a blokovaným dokumentem.

Předem vybrané regrese a důvody:

- `RadimHub.Profiles.Tests` 13/13, kvůli bráně v `ProfileStore`.
- `--image-redesign` 4/4 (sdílený model nastavení, číselné režimy výstupu, složka po restartu, stav dialogu), kvůli načítání, ukládání a `Restore`. Testy nově hledají `workspace.json`.
- `--preview-panel` 1/1, kvůli rozložení náhledu.
- `--image-batch-ui` 3/3 (potvrzené kolize se starým souborem, neměnný snapshot dávky, Skip a Number), kvůli migraci a skladbě nastavení.
- `--image-workspace` 4/4 (formáty, rozměry, metadata, výstupy), kvůli skladbě nastavení v panelu.

Konverze, benchmarky, ostatní UI testy Image Converteru, Shell, Rozcestník a Kalendář se neopakovaly, protože jejich cesty se nezměnily. Vizuální kontrola se neprováděla, protože viditelné UI se nemění. Po testech nezůstaly dočasné kořeny.

**C2 Koordinace zápisů a inicializace.** `ReentrantWriterGate` v `RadimHub.Storage` obaluje nereentrantní bránu obnovy. Nejvnější rozsah ve vlákně ji získá jednou, vnořené zápisy téhož vlákna se k zápůjčce připojí a jiné vlákno je odmítnuto. `ConverterSettingsStore` vytvoří jednu instanci a předá ji i své knihovně profilů. Migrace (ochrana starého souboru, kopie, profil, dokument) i první uložení (profil, dokument) proto běží pod jedinou zápůjčkou. Při obsazené bráně se nezapíše nic, ani kopie, což mění popis C1. Shell v C3 musí vytvořit jedinou `ReentrantWriterGate` nad `RecoveryLifecycle.EnterWriter` a předat ji modulu i sdílené službě profilů. [Brána](../src/RadimHub.Storage/ReentrantWriterGate.cs)

Inicializace zapisuje počáteční profil před `workspace.json`, který se vytváří jen jako nový soubor. Existence dokumentu tedy znamená dokončenou inicializaci a nepotřebuje nové pole schématu:

- Přerušená inicializace bez dokumentu se při dalším uložení nebo otevření zopakuje. Migrace znovu použije profil se shodným obsahem, první uložení nové instalace vytvoří tovární „Výchozí“ jen do prázdné knihovny. Duplicita nevznikne.
- Po dokončené inicializaci se profil nikdy znovu nevytváří, takže úmyslně smazaný profil zůstane smazaný. Výjimkou je ruční smazání samotného `workspace.json`, které se chová jako nová instalace.
- Selže-li zápis profilu nebo nelze knihovnu otevřít (I/O, práva, ochrana cesty), první uložení selže a migrace se zablokuje do dalšího otevření. Nic se neoznačí za dokončené. Poškozená, ale čitelná knihovna se nepřepíše a inicializace proběhne bez profilu s hláškou.
- Uživatel, který si před prvním automatickým uložením uloží vlastní profil, další tovární profil nedostane.

Ochrana `LocalStoragePath` (pevný místní svazek, bez přesměrování, včetně sidecaru `.write.lock`) se kontroluje před čtením i zápisem `workspace.json`, před čtením starého souboru, u cesty migrační kopie a přes nový volitelný parametr `requireLocation` v `ProfileStore` před každým čtením a zápisem knihovny. Modul proto nově odkazuje na `RadimHub.Restore`.

**C2 Profily v modulu.** Nahoře v postranním panelu je „Pracovní profil“: rozbalovací výběr, stav a dělené tlačítko „Uložit do profilu“ s nabídkou „Uložit jako nový…“ a „Zahodit změny“. [UI profilů](../src/Modules/ImageConverter/ImageConverter.Module/ConverterWorkspace.Profiles.cs)

- Aktivní profil je při otevření poslední aktivní, jinak výchozí. Stav ukazuje „Uloženo v profilu“, zvýrazněné „● Neuložené změny“, nebo výzvu bez aktivního profilu. Rozdíl se počítá proti uloženému profilu v normalizované podobě panelu a přetrvá i po restartu, protože koncept se ukládá zvlášť.
- Automatické ukládání konceptu (OK v rozšířeném nastavení, ukončení, přepnutí profilu) profil nikdy nemění. Profil se mění jen tlačítkem Uložit, Uložit jako nový nebo potvrzeným uložením při přepnutí.
- Uložit kontroluje revizi profilu. Když ho mezitím změnil nebo smazal jiný klient, uložení se odmítne s hláškou, nastavení zůstane a nová uložená podoba se stane základem. Druhé Uložit pak vědomě přepíše, Zahodit načte uloženou verzi. Smazaný aktivní profil přestane být aktivní a nastavení lze uložit jako nový.
- Uložit jako nový nabídne název („<aktivní> (kopie)“ nebo „Nový profil“). Obsazený nebo neplatný název se ukáže přímo v dialogu, nový profil se stane aktivním a posledním aktivním. Bez aktivního profilu hlavní tlačítko rovnou nabízí Uložit jako nový.
- Přepnutí bez změn proběhne hned. S neuloženými změnami se dialog zeptá: Uložit a přepnout (výchozí), Zahodit a přepnout, Zůstat (Esc). Nepovedené uložení přepnutí zruší. Přepnutí zapamatuje poslední aktivní profil.
- Ovládací prvky profilu jsou součástí základního nastavení, proto je běžící dávka zablokuje spolu s ním. Volání profilových operací během dávky nic neudělá a požadavek dávky drží svůj snapshot.
- Nečitelná knihovna nechá modul funkční. Profily jsou nedostupné s důvodem v popisku a souboru se nic nedotkne.

Předem vybrané regrese C2 a důvody:

- `RadimHub.Profiles.Tests` 13/13, kvůli parametru `requireLocation` v `ProfileStore`.
- Release build celého řešení, kvůli nové `ReentrantWriterGate` ve sdíleném `RadimHub.Storage` (jen přidaný soubor) a nové referenci modulu.
- `--image-redesign`: sdílený model a jeden ovládací prvek na hodnotu (nové prvky v základním panelu), fokus a klávesnice, stav dialogu, číselné režimy výstupu, složka po restartu, zámek nastavení během dávky s navigací a motivem, kontrast zakázaných popisků během dávky a geometrie obou motivů ve 100–200 % a malém okně.
- `--image-workspace`: struktura, klávesnice, pořadí tabulátoru a minimální rozložení, oba motivy a měřítka, zámek nastavení během dávky, výstupy a snapshot, navigace Shellu a motivy.
- `--image-batch-ui`: neměnný požadavek během dávky, minimální plocha a navigace s motivem během dávky.
- `--preview-panel` 1/1, kvůli automatickému ukládání rozložení.
- `--module-layout-f11` (obsah a geometrie postranního panelu) a UI část `--module-design` (rozložení postranního panelu a přepínání motivu), protože postranní panel Image Converteru má nové prvky.

Neopakují se konverze, benchmarky, 5 000 souborů, velké náhledy a zdroje GDI, Shell, Rozcestník, Kalendář ani XML. Jejich cesty se nezměnily, `ProfileStore` a `RadimHub.Storage` jen přidávají volitelné API.

Ověření C2 (3. 12. 2026): Release build celého řešení `RadimHub.slnx` proběhl bez chyb a varování. `packages.lock.json` testů ImageBatch se aktualizoval kvůli nové referenci na `RadimHub.Restore`. Sada `--settings-imageconverter` prošla 19/19: 10 testů C1 (dva upravené na jedinou zápůjčku a migraci bez kopie při obsazené bráně) a 9 nových testů C2:

- reentrantní brána (vnoření, jiné vlákno, uvolnění, selhání získání),
- migrace a první uložení pod jedinou zápůjčkou nereentrantní brány, obsazená brána bez jakéhokoli zápisu,
- přerušené první uložení bez duplicity, smazaný profil se po nové instalaci ani migraci neobnoví, selhání profilu zastaví první uložení, vlastní profil bez dalšího továrního,
- junction v datové složce, místo sidecaru, v `migration\` a v `profiles\`,
- UI: značka změn, automatické uložení bez změny profilu, Uložit, Uložit jako nový se zrušením a obsazeným názvem, Zahodit,
- přepnutí bez dotazu a se Zůstat, Zahodit, Uložit i nepovedeným uložením, výběr přes rozbalovací seznam,
- cizí změna a smazání aktivního profilu, nečitelná knihovna,
- nová instalace převezme profil z prvního uložení a neuložené změny přetrvají restart,
- skutečná dávka zablokuje profily a drží snapshot.

Regrese: `RadimHub.Profiles.Tests` 13/13, `--image-redesign` 8/8, `--image-workspace` 6/6, `--image-batch-ui` 3/3, `--preview-panel` 1/1, UI `--module-design` 2/2 a `--module-layout-f11` 3/4. Selhání „F1.1: shared brand, sidebar content and module switching“ je známé nesouvisející: kontroly postranního panelu Image Converteru v témže testu prošly a test padá až na očekávaném zástupném textu „Připravovaná funkce“ v sekci Prohlížeč XML. Kód XML Feed Exploreru ani test se od `8bc295b` nezměnily.

Vizuální kontrola: snímky živého Shellu v tmavém i světlém motivu (profil bez změn a se změnami, malé okno, dialog přepnutí, dialog názvu s chybou i bez ní) v ignorovaném `artifacts/spb-07c/screenshots-c2/`. Kontrola odhalila šedý text povoleného tlačítka Uložit v tmavém motivu a zbytečnou prázdnou plochu dialogu přepnutí. Obojí je opravené a nasnímané znovu. Otevřená nabídka děleného tlačítka se nesnímala. Po testech nezůstaly dočasné kořeny.

**C3.1 Opravy po review C2.**

- *Zápůjčka brány a vlákna.* Zápůjčka `ReentrantWriterGate` je svázaná s vláknem, které ji získalo. Uvolnění z jiného vlákna vyhodí `InvalidOperationException` a zápůjčka i brána zůstanou držené, takže je vlastník může uvolnit. Dokumentace zakazuje držet zápůjčku přes `await` nebo ji předávat jinému vláknu.
- *Nečitelná knihovna.* Všechny větve se chovají stejně. Když knihovnu nelze otevřít nebo přečíst (poškození, I/O, práva, ochrana cesty, při otevření i později), první uložení selže a migrace se zablokuje s důvodem. Hodnoty starého souboru jsou v modulu k dispozici, ale nic se neoznačí za dokončené. Po opravě knihovny proběhne inicializace normálně. Po dokončené inicializaci knihovna k ukládání konceptu potřeba není, profily jsou jen nedostupné.
- *Koncept a profil.* `workspace.json` nese `activeProfileId` zapsané atomicky s konceptem. Pole přibylo do verze 1, protože formát ještě nebyl vydán. Přiřazení konceptu se po restartu bere jen z dokumentu, `LastActiveId` knihovny je preference, která se mu při otevření modulu přizpůsobí. Přepnutí profilu i uložení jako nový nejdřív zapíše koncept s novým profilem a teprve potom poslední aktivní profil. Když se koncept zapsat nepodaří, přepnutí se nezapamatuje a po restartu platí předchozí profil. Smazaný přiřazený profil nechá koncept bez profilu s hláškou. Jen chybějící nebo nečitelný dokument (nová instalace, přerušená inicializace) převezme preferovaný profil. První uložení nové instalace přiřadí koncept k profilu, který vytvořilo.

Ověření C3.1: `--settings-imageconverter` 22/22. Tři nové testy pokrývají uvolnění z cizího vlákna, nečitelnou knihovnu ve všech větvích a přerušené přepnutí s restartem. Tři dřívější testy jsou upravené na nové chování (blokovaná migrace při nečitelné knihovně, přiřazení prvního uložení, odmítnuté první uložení v UI). Regrese `--image-redesign` 3/3 (číselné režimy, složka po restartu, stav dialogu) a `--preview-panel` 1/1 kvůli změněnému ukládání konceptu. Viditelné UI se nezměnilo, přibyly jen texty stavového řádku, proto bez vizuální kontroly.

**C3.2 Záloha a obnova Image Converteru.** Adaptér a dva cíle obnovy jsou ve vlastním sestavení modulu. Registraci v `HubComponents` doplní C3.3. [Přenos a plánovač](../src/Modules/ImageConverter/ImageConverter.Module/ImageConverterTransfer.cs)

- *Payload verze 1.* Obsahuje pracovní koncept s přiřazeným profilem, rozložení náhledu, celou knihovnu profilů a výchozí a naposledy použitý profil. Parametry dávky enginu zůstávají místní a při obnově se zachovají. Migrační kopie, starý soubor, vstupy, obrázky, náhledy, cache ani historie dávky se nepřenášejí.
- *Čtení pro zálohu.* Čtení nic nezakládá. Chybějící `workspace.json` se čte jako při startu modulu: z původního souboru nebo z továrních hodnot, bez vymyšlených profilů. Poškozený dokument nebo knihovna zálohu komponenty odmítne. Přiřazení ke smazanému profilu se nepřenese. Validace payloadu používá pravidla konceptu a knihovny (jedinečná ID a názvy, platné odkazy výběru).
- *Cíle obnovy.* `imageconverter.workspace` má skupiny Koncept a Náhled, `imageconverter.profiles` jednotlivé profily a skupinu Volba profilů. Obě se obnovují vždy společně. Nečitelný místní dokument nebo knihovnu obnova v žádném režimu nepřepíše.
- *Nahrazení.* Převezme knihovnu, výběr, koncept s přiřazením i rozložení ze zálohy. Místní parametry dávky zůstanou.
- *Sloučení.* Nic nemaže, zachová místní pořadí a nové profily přidá v pořadí zálohy. Stejné ID s jiným obsahem nebo názvem je konflikt identity: ponechat místní, použít importovaný na místě, nebo vytvořit kopii s novým názvem a ID. Pokud by importovaný název kolidoval s jiným místním profilem, konflikt zůstane. Nový profil s obsazeným názvem je konflikt názvu: přeskočit, nebo přejmenovat. Rozdílný výběr, koncept a rozložení jsou konflikty skupin.
- *Přiřazení konceptu.* Převzatý koncept si profil ponechá jen tehdy, když tento profil s obsahem ze zálohy v knihovně jistě bude. Při nahrazení vždy. Při sloučení jen tehdy, když místní knihovna má stejný profil se stejným obsahem, nebo nemá jeho ID ani název. Jinak se koncept převezme bez profilu, takže se nikdy nepřiřadí jinému profilu. Ponechaný místní koncept zůstává u místního profilu.
- *Přemapování cest.* Absolutní výstupní složka se přemapuje v konceptu i v každém profilu před porovnáním. Relativní nebo neplatné hodnoty zůstanou beze změny.
- *Zmrazení modulu.* `ImageConverterModule.TryFreezeForRestore()` obnovu odmítne při běžící dávce, exportu CSV nebo otevřeném rozšířeném nastavení. Neuložený koncept nejdřív uloží, aby s ním plán počítal a ponechaný místní koncept obnovu přežil. Když uložení selže, obnovu odmítne a koncept zůstane beze změny. Zmrazený modul zakáže nastavení, profily, přidávání a spuštění dávky. Úložiště konceptu každý zápis odmítne a modul při zavření nic neuloží. Modul vytvořený během zmrazení se zmrazí bez ukládání.
- *Zastaralý zápis.* Po neprovedené obnově (rollback na stejné bajty) se zápis znovu povolí a funguje. Po dokončené obnově se zmrazení neuvolňuje. I uvolněné úložiště konceptu a relace knihovny odmítnou zápis, protože jejich revize předchází obnově.

Předem vybrané regrese C3.2 a důvody:

- `RadimHub.Profiles.Tests`, protože čtení, kontrola hlavičky a validace knihovny jsou nově statické a sdílí je kodek celé knihovny.
- Celá sada `--settings-imageconverter`, protože úložiště konceptu má nový příznak zmrazení a pracovní plocha nové podmínky povolení ovládacích prvků a ukládání při ukončení.
- Release build celého řešení kvůli novým veřejným typům v `RadimHub.Profiles` a v modulu.

Neopakují se `--image-workspace`, `--image-redesign`, `--image-batch-ui` ani `--preview-panel`. Mimo zmrazení se jejich cesty nezměnily, nové podmínky jsou bez obnovy vždy splněné. Shell, Rozcestník, Kalendář a XML se v C3.2 nemění.

Ověření C3.2: Release build celého řešení bez chyb a varování. `RadimHub.Profiles.Tests` 13/13. `--settings-imageconverter` 30/30, z toho 8 nových testů: round trip bez parametrů dávky a migračních dat, čtení starší, nové a poškozené instalace, nahrazení s místními parametry dávky a odmítnutím nečitelných dat, sloučení se všemi druhy konfliktů a opakované sloučení beze změn, pravidla přiřazení konceptu, přemapování cest, zmrazení s odmítnutím (otevřené rozšířené nastavení, neuložitelný koncept) a ochrana před zastaralým zápisem po rollbacku i po dokončené obnově. Viditelné UI se mimo zmrazený stav nezměnilo. Zmrazení jen zakazuje stávající prvky a mění text stavového řádku, proto bez nových snímků. Snímky centrální stránky Profily přinese C3.3.

**C3.3 Sdílené služby, registrace a centrální správa profilů.**

- *Jedna instance.* `ImageConverterServices` je jediný vlastník datové složky, reentrantní brány zápisů a knihovny profilů Image Converteru pro celou aplikaci. Úložiště konceptu, profilové ovládání modulu i centrální stránka Profily používají stejný `ProfileStore`. Zápisy úložiště konceptu a knihovny se proto vždy připojí k jediné zápůjčce brány. Knihovna se otevře až při prvním použití a jen čte. Když ji nelze otevřít, každé použití nahlásí důvod a soubor zůstane beze změny. [Služby](../src/Modules/ImageConverter/ImageConverter.Module/ImageConverterServices.cs)
- *Produkční zapojení.* `Program` vytvoří služby pro produkční složku modulu a předá je modulu i nastavení Shellu. Brána obnovy se k nim připojí až v SPB-07E, do té doby produkce bránu nepředává. Modul odmítne služby jiné datové složky.
- *Registrace.* `HubComponents` registruje poskytovatele Image Converteru (záloha a oba cíle obnovy) a komponenta patří mezi povinné. Registrace ani export nic nezakládají. Produkční Shell `HubComponents` dál nepoužívá, globální obnova a plánovač zůstávají vypnuté do SPB-07E.
- *Centrální správa.* `RadimHub.Profiles` nabízí neutypované rozhraní `IProfileLibrary` a adaptér `ProfileLibrary<T>`. Stránka Profily pracuje jen s tímto rozhraním. Rodina „Profily konverze“ umí vytvořit profil s továrními hodnotami, přejmenovat, duplikovat, odstranit, nastavit výchozí a poslední aktivní profil, exportovat a importovat. Obsah ukazuje jen ke čtení jako souhrn (formát a kvalita, rozměry, ořez a metadata, výstup a kolize), upravuje se v modulu. Uložit koncept je u ní zakázané. [Knihovna](../src/RadimHub.Profiles/ProfileLibrary.cs)
- *Souběh pohledů.* Modul při zobrazení znovu načte knihovnu. Převezme přejmenování a nové profily, ponechá aktivní profil a neuložené změny. Odstraněný aktivní profil odpojí a nastavení zachová. Stránka Profily se při zobrazení také načte znovu, neuložený upravitelný koncept zachová. Nečitelná knihovna se na stránce ukáže jako chyba místo pádu.

Předem vybrané regrese C3.3 a důvody:

- `--settings-ui`, protože se změnila stránka Profily (rozhraní knihovny, načítání, zakázání uložení) a konstrukce nastavení v `MainForm`.
- `--settings-rozcestnik`, protože společné scénáře 18–22 používají `HubComponents` se změněným seznamem povinných komponent a poskytovatelů.
- Celá sada `--settings-imageconverter`, protože úložiště konceptu, pracovní plocha a modul se nově skládají ze sdílených služeb.
- `--image-workspace`, protože modul při zobrazení znovu načítá knihovnu a test pokrývá navigaci Shellu mezi moduly a motivy.
- Release build celého řešení.

Neopakují se `RadimHub.Profiles.Tests` (jen přidaný soubor), `--shell-ui` a ostatní testy Shellu bez rodin profilů (cesta bez rodin je beze změny) ani testy Kalendáře a XML.

Ověření C3.3: Release build celého řešení bez chyb a varování. Nové testy 3/3: jedna zápůjčka nereentrantní brány obnovy pro úložiště i sdílenou knihovnu včetně odmítnutí při držené bráně, registrace povinného poskytovatele bez čtení a zakládání dat, centrální správa nad sdílenou knihovnou s návratem do modulu (přejmenování, duplikace, odstranění, odpojení odstraněného aktivního profilu, souhrn jen ke čtení). `--settings-imageconverter` 33/33 (C1 až C3), `--settings-ui` 4/4, `--settings-rozcestnik` 14/14 (společné scénáře upravené na šest cílů obnovy), `--image-workspace` 28/28. Vizuální kontrola stránky Profily s rodinou Image Converteru v tmavém i světlém motivu a v malém okně (`artifacts/spb-07c/screenshots-c3/`): čitelný souhrn, zakázané Uložit koncept, bez ořezu. Malé okno stránku posouvá jako dosud.

### Integrace SPB-07C s hlavní větví

Uživatel schválil merge commit `main` na `63c2e67` do pracovní větve z `b9dd565`.
Kalendář zachovává funkce 0.2.0 i ochranu editoru při obnově. Zmrazení zakáže tlačítko kopírování týdne a společná obsluha zkratky i tlačítka ověří stav před pokusem uložit koncept nebo zapsat do schránky. Testovací spouštěč zachovává `--only`, `--clipboard`, `--restore` i režim podřízeného zapisovače.

Image Converter přebírá 0.4.1 s opravou XMP v enginu a používá profilové a zálohovací služby SPB-07C. Při otevření seznamu se znovu načte knihovna a aktuální profil se určí podle GUID. `FluentComboBox` zachytí vybranou položku po dokončení tohoto načtení. Posun nativního výběru myší nebo šipkami pak značku nepřesune.

Produkční obnova i plánování automatických záloh čekají na SPB-07E. Katalog XML v14, migrace z v12 a individuální formát mapování v4 přecházejí z `main`. Přenosný datový model XML se projedná před SPB-07D.

Release sestavení celého řešení v zamčeném režimu obnovy balíčků prošlo bez chyb a varování. Před sloučením bylo evidováno 203 testovacích cest na `main` a 202 na pracovní větvi. Všechny jsou zastoupeny ve 222 cestách po sloučení. Hodnoty `Version` všech 28 projektů z `main` souhlasí včetně Shellu 0.4.0, Rozcestníku 1.13.0, Kalendáře 0.2.0, Image Converteru 0.4.1, XML Feed Exploreru 0.5.0 a XmlWorkeru 0.4.0. Test verzí a kompatibility API prošel 1/1.

- Image Converter `--settings-imageconverter` 36/36 včetně označení přejmenovaného profilu podle identity po přeřazení a obou scénářů se snímky. `--fluent-combo` 2/2, `--settings-ui` 4/4, `--settings-rozcestnik` 14/14, vybrané scénáře pracovního rozhraní `--image-workspace` 8/8. Regrese enginu ImageProcessing 175/175 včetně všech šesti případů XMP. Jejich běžný spouštěč je součástí sady enginu bez vlastního přepínače.
- Kalendářová datová sada 41/41 včetně souběhu podřízeného zapisovače. `--restore` 12/12 včetně blokace kopírování tlačítkem a zkratkou při zmrazení, obnovení kopírování po uvolnění a snímků. Samostatný běh nového scénáře přes `--restore --only "week copy"` prošel 1/1. Běžné UI scénáře 37/40. Úzký měsíční přehled a výška záhlaví při zmenšení okna selhávají se stejnými hodnotami i v přímém sestavení `63c2e67`. Výchozí UI sada zahrnula měření 5 000 poznámek. Hledání naměřilo 1 123 ms proti hranici 1 000 ms. Kód `RunSearch` a `CalendarQueries` je shodný s `main`. Měřilo se nad dokumentem už načteným v paměti. Měření se neopakovalo. Skutečná systémová schránka se při testování neměnila.
- F1.1 na `63c2e67` původně selhává na zástupném textu odstraněném při implementaci Prohlížeče XML. Test nyní po volbě sekce ověřuje viditelné tlačítko k otevření souboru. Tato podmínka po merge prochází. Zbytek sady vykázal převzaté potíže s ořezem popisku značky a kontrastem indikátoru výběru. Oba problémy mají stejné hlášky při přímém běhu na `63c2e67`. Integrační průchod se po ověření Prohlížeče XML zastaví také na kontrole popisku značky.
- XML `v6a`, `v6b-policy` a `v6b-index` prošly na syntetických datech. Pokrývají migraci katalogů v12 a v13 do v14, starší revize, round-trip profilu v4 s politikou `Overflow` a chování Stop a Omit. Globální přenos XML patří k dosud neregistrovanému adaptéru SPB-07D.
- Vizuálně ověřeny oba motivy na syntetických snímcích zmrazeného Kalendáře a centrálních profilů. Na snímku rozbalovacího seznamu je značka u potvrzené položky a zvýraznění u položky pod kurzorem. Vyšší fyzické DPI se při této integraci neověřovalo. Snímky a logy jsou lokálně v `artifacts/spb-07c-integration/`. Ostatní zátěžové benchmarky se nespouštěly. Úplná regrese patří před vydání.

| Blok a závislosti | Implementace | Akceptační kritéria |
|---|---|---|
| **SPB-02** po review SPB-01 | Extrahovat úzkou technickou část bezpečného úložiště ze Shellu a Kalendáře. Doplnit očekávanou revizi, serializaci zápisů, ochranu prvního vytvoření, typované výsledky čtení, body napojení migrací a lokálních kopií. Rozcestník zachová vlastní protokol. | Schémata 1 a existující chování obou referenčních klientů jsou zachované. Neplatný, neznámý, zamčený či externě změněný soubor se nepřepíše. Dva současné kooperující zápisy z téže revize nemohou oba uspět. Závod při prvním vytvoření zachová cizí soubor. Při injekci chyby před publikací zůstane původní bajtový obsah. Migrační vstup bez ověřené kopie selže před zápisem. |
| **SPB-03** po SPB-02 | Dodat engine rodin profilů a typované adaptéry, perzistenci metadat výběru, pracovní koncept a individuální formát. Ověřit na modelovém klientovi a typech prvních modulů bez předčasného zapojení produkčního UI. | Vytvoření, přejmenování, duplikace, smazání, výchozí a poslední aktivní volba, pravidla kolizí a import/export procházejí cílenými testy. Pracovní koncept nepřepíše uložený profil. Souběžná změna z druhého klienta je vidět a neztratí se. Profil jedné rodiny nelze použít v jiné. |
| **SPB-04** po SPB-02/03 | Dodat registr, přenosnou obálku, validátor a zápis globálního JSON, výchozí výběr, selektivní export a správu plánovaných kopií včetně lokální retence a externí publikace. Použít smluvní adaptéry a syntetické payloady do integrace skutečných komponent. | Výstup je jeden ověřitelný soubor. Round-trip ponechá všechna podporovaná data, vynechaný adaptér se vůbec nečte, neznámá obálka či změněný obsah se odmítnou. Duplicity, limity, tajné hodnoty ve strukturovaných polích a kolize názvů jsou pokryté. Po úspěchu běží retence 10 jen nad evidovanými vlastními automatickými kopiemi, připnuté, ruční a cizí kopie se nedotknou. Nedostupný vnější cíl nebrání vytvoření lokální kopie. |
| **SPB-05** po SPB-04 | Dodat plán nahrazení/sloučení, konflikty, přemapování, bránu, žurnál, body návratu a startovní zotavení. Ověřit kombinaci více souborů a transakčního SQLite adaptéru. | Oba režimy respektují stejný výběr komponent, změna revize invaliduje náhled. Bez ověřeného bodu návratu nedojde k první publikaci. Blokující konflikt se nikdy tiše nepřepíše. Simulace chyb a ukončení procesu před a po každém zápisu záměru, commitu či rollbacku končí ověřeným výsledkem nebo blokovaným stavem s dostupnými kopiemi. Opakování zotavení je idempotentní. |
| **SPB-06** po SPB-03 až SPB-05 | Postavit obrazovku Shellu a napojit motiv a O aplikaci. Připravit centrální správu profilů, dialogy výběru, náhled a potvrzení, cestu zotavení a bezpečnou diagnostiku. Pro ověření složitých stavů lze použít adaptéry s testovacími daty. | Ozubené kolečko otevře plnohodnotné nastavení, přepnutí motivu se promítne stejně jako dnes, sekce a navigace fungují klávesnicí. V obou režimech je vidět výběr a přesný dopad, u konfliktu nebo obsazenosti lze pokračovat bezpečnou volbou. Důležité stavy projdou vizuální kontrolou ve světlém/tmavém motivu, v malém okně a v rozsahu DPI podle standardu. |
| **SPB-07** po SPB-06 | Zapojit adaptéry Shellu a všech čtyř modulů, lokální přepínače, skutečné verze dokumentů, migrace a restart/reload. XML adaptér implementuje logický výřez a transakční validaci celé definice, zohlední místní stav. Doplnit integrační příklad registrace nové komponenty v testu. | Výchozí export obsahuje všech pět komponent a respektuje vynechání. Ověřený round-trip každé komponenty na čistém kořeni plus selektivní obnova v obou režimech. Původní Rozcestník čte a zapisuje výsledné schéma 4 a zámek odmítne kolidujícího držitele. Kalendář nestratí poznámku, ID ani pořadí při nahrazení. XML obnoví graf s politikami, mapováním a klíči, bez převzetí místních důkazů a oprávnění. Převzaté profily se upravují z místního i centrálního UI v jediném úložišti. Řízené zavření po obnově nesmí zapsat původní stav. |
| **SPB-08** po SPB-07 | Kvalifikovat migrace, Windows x64, pád a obnovu, interoperabilitu, reálné NAS/SMB/synchronizační scénáře a přenos mezi oddělenými prostředími. Zaznamenat důkazy a omezení. Vyhodnotit vydání komponent podle skutečných změn. | Kvalifikační matice rozlišuje čerstvé výsledky a dřívější důkazy s doloženou použitelností. Prokazuje obnovu z pádu také po novém spuštění aplikace a chování při souběhu. Reálné ověření externích cílů uvádí konkrétní zkoušené konfigurace a neověřené případy. Známé příčiny selhání se evidují, související nevysvětlené selhání blokuje dokončení. Před finálním vydáním kompletní regrese. Lokální testovací Release sestavení při vyžádání patří do `artifacts/current/`. |

### Rizika a otevřená rozhodnutí pro architektonické review

| Bod | Návrh k potvrzení nebo ověření |
|---|---|
| Přesný návrat XML může být velký a obsahuje místní data. | Schválit kapacitní preflight, místní přístupová práva, hranici viditelnosti a retenci interních kopií. Zdokumentovat rozdíl mezi přenosným JSON a důvěrným bodem návratu. Ověřit nativní způsob zotavení SQLite a chování starších verzí po rollbacku. U databáze s nečitelným nebo nepodporovaným stavem navrhnout samostatný asistenční postup bez přepsání originálu. |
| JSON výřez s citlivými URL a rozšiřujícími poli může být neúplný. | Schválit pravidlo pro klasifikaci přenositelných URL a zástupná data čekající na ruční doplnění. Potvrdit hranici přenosu neznámých rozšíření a očekávané chování rozpoznaných oblíbených položek. Import ani ověření nesmí znovu aktivovat práva nebo vykonat přenesený cíl. |
| Co přesně přenést z XML historie a z neaktivních revizí. | Výchozí návrh přenáší všechny bezpečně exportovatelné autorské revize v limitu a vždy uzávěr referencí politik i klíčů. Pokud plná sada limit překročí, export explicitně selže nebo nabídne schválený menší rozsah. Historické strukturální profily a zjištění jsou samostatná produktová volba. Doložit dopad nahrazení na místní historii, které se dotkne zrušení feedu nebo revize. |
| Souběh prvního vydání a kompatibilita s původním Rozcestníkem. | Ověřit dvě Windows relace a chování samostatného EXE opouštějícího relaci držitele. Vymezit podporovaný provoz ve stejné relaci. Uzavřít, zda budoucí protokol mezi relacemi připadá v úvahu jako samostatná změna obou produktů. |
| Ztráta procesu nebo výpadek úložiště při zápisu žurnálu. | Před SPB-05 potvrdit SQLite marker nebo rovnocenný transakční důkaz, lokální požadavky na perzistenci žurnálu a postup při chybě média. Když nelze prokázat původní či zamýšlený stav, je nutný blokovaný režim místo přepsání možné cizí změny. |
| Rozsah profilů a předvoleb. | Vymezit rodiny v Rozcestníku a Kalendáři, rozhodnout počáteční pojmenovaný profil po migraci Image Converteru a oddělení XML mapování od pracovních předvoleb. Schválit, zda se preference výběru modulu po restartu mají nově ukládat. |
| Provoz záloh a řízený restart. | Potvrdit kadenci, uživatelský výběr cílů, zásady pro přesměrované či synchronizované složky, viditelnost povinných kopií a přesné limity formátu. Pro první integraci vybrat bezpečně otestovatelnou variantu reloadu nebo restartu se zachováním konceptů. |

### Doporučený rozsah testování

- **Konfigurační a profilové jádro.** Formát a schéma včetně starších fixtures, první vytvoření, atomická publikace na kvalifikovaném lokálním svazku, poškozený JSON, externí změna a smazání, výpadek I/O a práva, dva procesy, neuložený koncept, kolize ID a názvu, přiřazení výchozího a posledního profilu, chybné nebo nepodporované rozšíření. Cílené sady Shell settings a Kalendář data po změně sdíleného zápisu. [Testy Shellu](../tests/RadimHub.Tests/Program.cs) · [Testy Kalendáře](../tests/RadimHub.Kalendar.Tests/DataTests.cs)
- **Přenos a zotavení.** Bajtově odlišný hash, limit a hloubka, duplicitní klíče a ID, nepodporované payloady, odlišná sada modulů, prázdné a chybějící stavy, integrita a reference po obou režimech, přesnost chráněné lokální kopie, cizí zásah mezi náhledem a potvrzením, zámky a pád mezi trvalým záměrem a zápisem výsledku. Zahrnout nedostatek místa, pád v rollbacku a nečitelný žurnál. Testovat rozšíření přes nový modelový adaptér i nedostupnost existujícího.
- **Modulové regrese.** Rozcestník lokální interoperabilita, zachování rozšíření a zámek v samostatném procesu. Image Converter čte stávající formát, zachová nastavení výstupu, rozložení a chování potvrzení. Kalendář porovná obsah, ID, data a pořadí při nahrazení a konflikty řazení při sloučení. XML testuje v12 i migrační fixtures, logický graf s klíči a revizemi, nezměněný místní důkaz proti novému neověřenému zdroji, přenos schématu a obnovu při běžícím plánovači. Secret fixtures obsahují nepravé hodnoty v URL, poli tajného zdroje, lokálním oprávnění i starém rozšíření. Výstup, náhled a diagnostiku ověřit bez úniku. [Testy Rozcestníku](../tests/RadimHub.Tests/RozcestnikIntegrationTests.cs) · [Image Workspace](../tests/RadimHub.Tests/ImageWorkspaceTests.cs) · [Testy XML katalogu](../tests/RadimHub.XmlFeeds.Tests)
- **UI a životní cyklus.** Ověřit přepínání motivu, ovládání klávesnicí, přístupné názvy, fokus, čitelnost, malou velikost, 100/125/150/200 % dle standardu, indikaci změn a nepřístupných dat, zrušení a návrat, potvrzení plánů, ponechání neuložených konceptů a restart. Povinné snímky v každém bloku se změnou UI. Ověřit především změněné cesty `ModuleHost`, `MainForm`, automatických úloh a editorů.
- **Cílová prostředí.** Čisté Windows x64 a offline lokální svazek, dvě instance či relace, skutečné UNC a mapovaná SMB cesta, odpojení před/po publikaci, chybějící práva, ztráta synchronizace, souběžné přejmenování a kolize se stejným jménem. Ověřit, že nezmizí okolní soubory a místní zálohy vzniknou i při výpadku. Pokud konkrétní NAS nebo synchronizační klient není k dispozici, zaznamenat přesnou mezeru kvalifikace.
- Testování používat s izolovanými syntetickými kořeny. Sdílenou změnu ověřit u přímých a skutečně ovlivněných konzumentů, celou sadu až podle integračního dopadu a před vydáním. Benchmarky obrazového enginu a XML indexu opakovat jen při prokazatelném dopadu. [Rozsah testování](../AGENTS.md)

## Stav předání

- **Dokončeno:** SPB-01 až SPB-07B prošly příslušným review, SPB-07B uživatel uzavřel 2. 12. 2026. SPB-07C C1 (datová vrstva, typovaný profil a migrace Image Converteru) je implementovaný a ověřený. C2 (reentrantní brána, dokončení přerušené inicializace, ochrana cest a profily v modulu) prošel review 3. 12. 2026. C3.1 (opravy po review C2) je implementovaný a ověřený. C3.2 (záloha a obnova Image Converteru, zmrazení modulu, ochrana před zastaralým zápisem) a C3.3 (sdílené služby, registrace v `HubComponents`, centrální správa profilů v produkci) jsou implementované a ověřené. Tím jsou splněné všechny body zadání C3.
- **Rozpracováno a zbývá:** společná kontrola integrace SPB-07C, návrh přenosného datového modelu XML Feed Exploreru, následně SPB-07D a SPB-07E.
- **Nově ověřeno při integraci:** `63c2e67` je začleněný merge commitem na pracovní větvi. Prošel Release build řešení, verze modulů, nové scénáře označení profilu a zmrazeného kopírování, případy XMP i migrace a výměna mapování XML. Převzaté chyby rozložení jsou doložené během přímo na `63c2e67`. Rozsah, nová měření a vizuální kontrola jsou v části „Integrace SPB-07C s hlavní větví“.
- **Nově ověřeno v C3.3:** Release build celého řešení, nové testy C3.3 3/3, `--settings-imageconverter` 33/33, `--settings-ui` 4/4, `--settings-rozcestnik` 14/14, `--image-workspace` 28/28, vizuální kontrola stránky Profily v obou motivech.
- **Ověřeno v C3.2:** Release build celého řešení, `RadimHub.Profiles.Tests` 13/13, `--settings-imageconverter` 30/30 (8 nových testů C3.2).
- **Ověřeno v C3.1:** `--settings-imageconverter` 22/22, `--image-redesign` 3/3, `--preview-panel` 1/1.
- **Ověřeno v C2:** `--settings-imageconverter` 19/19, `RadimHub.Profiles.Tests` 13/13, `--image-redesign` 8/8, `--image-workspace` 6/6, `--image-batch-ui` 3/3, `--preview-panel` 1/1, UI `--module-design` 2/2, `--module-layout-f11` 3/4 se známým nesouvisejícím selháním XML zástupného textu, Release build celého řešení bez chyb a varování, vizuální kontrola v obou motivech.
- **Známá omezení C2 a C3.1:** smazání samotného `workspace.json` se chová jako nová instalace a do prázdné knihovny znovu vytvoří tovární profil. Když knihovnu nejde otevřít nebo přečíst, první uložení a migrace zůstanou zablokované, dokud se knihovna neopraví a modul znovu neotevře. Nabídka děleného tlačítka nebyla snímána. Selhání XML testu F1.1 se eviduje pro práci na XML.
- **Známá omezení C3:** produkce zatím nepředává službám Image Converteru bránu obnovy a nevolá zmrazení. Obojí zapojí SPB-07E. Volba „Nastavit poslední aktivní“ na centrální stránce je jen preference, modul ji při otevření přizpůsobí profilu svého konceptu. Sloučení, které importovaný profil s konceptem přeskočí nebo přejmenuje, převezme koncept bez profilu. Obsah profilu Image Converteru nejde upravit centrálně, jen v modulu. Nečitelná knihovna zůstává pro celé spuštění aplikace nedostupná, dokud se neopraví a aplikace znovu nespustí.
- **Nově ověřeno v C1:** `--settings-imageconverter` 10/10, `RadimHub.Profiles.Tests` 13/13, `--image-redesign` 4/4, `--preview-panel` 1/1, `--image-batch-ui` 3/3, `--image-workspace` 4/4, Release build `RadimHub.Tests`, `RadimHub.Profiles.Tests` a `RadimHub.ImageBatch.Tests` bez chyb a varování.
- **Ověřeno v B3.1:** `--settings-rozcestnik-b31` 5/5, `--settings-rozcestnik` 14/14, regrese úložiště a integrace Rozcestníku 29/29, karty a zobrazení 4/4, UI integrace 1/1, vizuální kontrola karet v obou motivech.
- **Ověřeno v B3:** `--settings-rozcestnik` 14/14, regrese úložiště a integrace Rozcestníku 29/29, UI integrace Rozcestníku 1/1, Kalendář `--restore` 10/10, Release build dotčených projektů bez chyb a varování.
- **Převzaté výsledky:** B2 (`--settings-shell` 6/6, `--settings-integration` 10/10, průvodce obnovou 2/2, Shell UI 3/3), B1 (Kalendář data 25/25), Profiles 13/13, Backup 12/12, Restore 18/18, SPB-05.1 8/8, SPB-06 a nezměněné scénáře TaskService ze SPB-07A. Úplná regrese, SQLite crash testy, XML indexace, konverze, benchmarky, síťové a distribuční testy se neopakovaly.
- **Známá omezení:** produkční Shell zatím nepoužívá `HubComponents`, nepředává bránu Kalendáři, Rozcestníku ani úložištím Shellu a nevolá zmrazení ani `Retire`. To vše zapojí SPB-07E spolu s konzistentním snapshotem obou dokumentů Shellu. Ochrana cest nepokrývá pevné odkazy dokumentu a nekooperující zápis mezi kontrolou a publikací, obojí patří do bezpečnostní kvalifikace SPB-08. Rozcestník nepřenáší neklasifikovaná rozšíření a citlivé cíle jinam než na tatáž místní data, neúplné odkazy se doplní ručně. Rozpoznání tokenu v úseku cesty je heuristika: krátké nebo čitelně vypadající tajné úseky projdou, delší čitelné úseky s číslicemi se naopak zbytečně zakryjí. Toto omezení posoudí bezpečnostní kvalifikace SPB-08. Průvodce obnovou nabízí zatím obecné volby konfliktů, doménově povolené volby Rozcestníku doplní SPB-07E. Kontroly kolizí Rozcestníku jsou kvadratické, limit payloadu je 10 000 odkazů a 1 000 skupin.
- **Verze:** B1 až B3 rozšiřují Kalendář, Rozcestník, Core, Restore, Integration a Shell bez změny schémat a modulového API. Verze se podle zadání nezvyšují, vydání se posoudí s produkční integrací RH-050.
- **Známá omezení C1:** migrace běží jen v modulu, takže dokud se Image Converter po aktualizaci neotevře, zůstává autoritativní starý soubor. Starší sestavení dál čtou a zapisují jen starý soubor, jejich pozdější změny se do nového dokumentu nepřenesou. Pokud byly profily vytvořené dřív než migrace (až po zapnutí centrální správy v C3), poslední aktivní profil se nepřepíše a koncept může být proti němu označen jako změněný.
- **Verze:** C1 až C3 rozšiřují Image Converter, `RadimHub.Profiles`, `RadimHub.Storage` a Shell jen přidaným API bez změny modulového API a schémat. Verze se podle zadání nezvyšují, vydání se posoudí s produkční integrací RH-050.
- **Předání:** společná kontrola výsledku sloučení před návrhem přenosného datového modelu XML. `artifacts/current/` zůstává na dosavadním sestavení. Pro zopakování integračního ověření na jiném počítači je potřeba sestavit řešení v Release. Centrální správa profilů Image Converteru je v Nastavení › Profily.
