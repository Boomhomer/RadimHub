# RadimHub – Settings, Profiles & Backup (RH-050)

> **Stav od SPB-V2-CLEANUP (vydáno 14. 12. 2026, Shell 0.10.0):** zálohování a obnova v Nastavení
> používají jen Backup V2. Stránky ruční zálohy, automatických záloh a obnovy formátu V1 a plánovač V1 popsané níže byly
> odstraněny; formát V1 zůstává jen interně pro testy a startovní zotavení. Profily, jejich export a import se nemění.
> Viz [SPB_V2_CLEANUP](SPB_V2_CLEANUP.md) a [provozní postupy](RECOVERY_OPERATIONS.md). Text níže je historický záznam RH-050.

## System Tray – RH-071 od Shellu 0.11.0

Nastavení se dál otevírá na stránce Vzhled. V části **Obecné** jsou čtyři nezávislé volby, ve výchozím stavu vypnuté. Minimalizaci do systémové oblasti, skrytí při zavření a skrytý start přenáší záloha Shellu ve skupině Okno. Před návratem ke staršímu Shellu tyto tři volby vypněte, aby se uložilo nastavení bez pole `tray`.

Spuštění po přihlášení platí pouze pro místní účet Windows. Obnova ho nemění. Před přesunutím aplikace volbu vypněte a po přesunu ji znovu zapněte z nového umístění. Skryté okno obnovíte dvojklikem na ikonu u hodin. Aplikaci ukončíte příkazem **Ukončit RadimNexus** v nabídce ikony. [Podrobnosti RH-071](SYSTEM_TRAY_RH071.md).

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
| Shell, `<hub>\Shell\settings.json` | JSON schéma 1, camelCase. Motiv, geometrie normálního okna a maximalizace. Od RH-066 RN-03.1 volitelný `homeLayout` (stabilní ID rozložení Domů, zapisuje se jen pro jiný režim než výchozí `classic-grid`; neznámé platné ID se zachová, zobrazí se Classic Grid). Payload zálohy Shellu zůstává ve verzi 1 se stejným volitelným polem ve skupině Vzhled ([RadimNexus](RADIMNEXUS.md#rozhodnutí-o-kompatibilitě-nastavení-posouzení-podle-bodu-11)). | Načtení při konstrukci okna. Uložení po potvrzení změny motivu a při řízeném zavření. Neplatné schéma, neznámé nebo duplicitní klíče, chybné hodnoty nebo chyba čtení blokují zápis, dočasně platí výchozí hodnoty. Chybějící soubor je samostatný stav. Při zápisu se používá SHA-256 původních bajtů, soubor v cílové složce, `CreateNew`, `WriteThrough`, `Flush(true)` a `File.Move` s přepsáním jen při dříve existujícím cíli. |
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
| Shell `homeLayout` (RH-066) | Aktualizace: soubor i payload bez `homeLayout` se čtou beze změny jako Classic Grid. Známé ID se použije, neznámé formálně platné ID (z novější verze) se zachová a zobrazí se Classic Grid, formálně neplatné se odmítne jako jiné neplatné hodnoty schématu 1. Downgrade: verze před RH-066 (Shell 0.5.0) mají pevný seznam klíčů a payload bez neznámých členů, takže `settings.json` nebo zálohu Shellu s jiným než výchozím rozložením odmítnou (nastavení: výchozí hodnoty, upozornění a zablokovaný zápis, soubor se nemění; obnova: payload Shellu nepřečte a obnovu nastavení Shellu z takové zálohy odmítne už při přípravě, před zápisem). Bezpečný postup před návratem ke starší verzi: přepnout na Classic Grid (klíč zmizí), případně potom vytvořit novou zálohu. Validace se kvůli downgradu neoslabuje ([RadimNexus RN-04](RADIMNEXUS.md#c1--kompatibilita-nastavení-a-záloh)). |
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

Před obnovou host vyřeší s uživatelem rozpracované koncepty. Nevyřešený koncept operaci odmítne a zůstane zachován. Shell RadimNexus navíc odmítne každou obnovu, dokud je v relaci modul, jehož pracovní kontext se při zavření záložky nepodařilo uvolnit (RH-066 RN-02.1); odmítnutí proběhne před zmrazením editorů a vyžaduje restart aplikace. Host zmrazí editory a přijímání dotčených úloh, požádá o zrušení a vyčká na konec úloh i callbacků. Teprve poté získá `restore.lock`, následně zámky cílových úložišť podle ordinálního pořadí stabilních ID cílů a nakonec vnitřní zámek dokumentu nebo SQLite transakci. Při rollbacku prochází cíle v opačném pořadí. Pod bránou se nečeká na UI ani na ukončení úloh. Běžný zapisovač drží bránu od vstupu až po dokončení publikace. Po commitu zůstávají lokální zápisy a dotčené úlohy pozastavené a host může požádat o zavření bez ukládání. Odmítnuté zavření lze zopakovat. Infrastruktura druhý proces sama nespouští. Nekooperující procesy, starší EXE, fyzická ztráta média a už běžící externí editory vyžadují zvláštní koordinaci a zůstávají mimo tuto záruku.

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

> **RH-077 CAL-S1 (nevydáno):** Kalendář exportuje payload verze 2 (`schemaVersion` dokumentu, volitelné `start`, `durationMinutes`, `detail` a objekt `layout` s preferencí rozložení) a payload 1 dál obnovuje převodem podle původního striktního kontraktu. Přibyl druhý cíl obnovy `kalendar.workspace` pro `workspace.json`; Shell má tedy deset cílů obnovy. Starší sestavení označí payload 2 jako nepodporovaný bez blokování ostatních komponent. Podrobnosti v [CALENDAR_RH077.md](CALENDAR_RH077.md#128-zálohy-payload-2-cal-r03). Odstavec níže popisuje stav do Calendaru 0.4.0.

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

Doplnění IC-B (7. 12. 2026): payload profilu Prismu a `workspace.json` přešly jednosměrně na verzi 2 (řaditelné
úpravy). `ProfileFamily` nese nejnižší podporovanou verzi a převod, `ProfileStore` převede starší knihovnu přes
`WriteMigration` s kopií v `migration\`; adaptér zálohy Prismu obnoví i payload 1. Návrat ke staršímu sestavení
není bezeztrátový, viz [PRISM_IC_B.md](PRISM_IC_B.md), kap. 5.

Doplnění IC-C (8. 12. 2026): payload profilu Prismu i `workspace.json` zůstávají ve verzi 2 bez migrace. Krok
`resize` dostal volitelná pole `filter`, `padAnchor`, `ratio` a `fit` a režimy/kotvy rozšířené na konci výčtů; nové
typy kroků jsou `crop`, `autoCrop`, `canvas` a `border` s parametry jen u svého kroku. Pole se zapisují jen při
nevýchozí hodnotě, takže profil a záloha bez funkcí IC-C jsou bajtově shodné s IC-B. Starší sestavení (IC-B) čte
s `UnmappedMemberHandling.Disallow` a řetězcovými výčty, proto profil s novými hodnotami odmítne celý (ověřeno
skutečným sestavením IC-B, 12/12 variant); pracovní nastavení a záloha nesou tentýž tvar profilu. Adaptér zálohy a obnovy se neměnil.
Viz [PRISM_IC_C.md](PRISM_IC_C.md), kap. 3.4.

Doplnění IC-D (8. 12. 2026): payload profilu Prismu a `workspace.json` zůstávají ve verzi 2; nový typ kroku `overlay`
(odkaz `assetId` na podklad knihovny) a volitelný člen konverze `targetSize` se zapisují jen při použití, profily bez
nich jsou bajtově beze změny a starší sestavení je odmítne. Binární podklady leží mimo profily ve spravované knihovně
`assets\library.json` + `assets\blobs\<sha256>.bin` (striktní manifest `radimnexus-prism-assets` v1). Export profilu
s grafikou je balíček `radimnexus-prism-profile-package` v1 (profil + použité podklady s ověřením SHA-256); profil
bez grafiky se exportuje jako dřív. Záloha Prismu má **payload 3** s celou knihovnou; payload 2 se čte jako „bez
podkladů“ (a nesmí `assets` obsahovat), payload 1 jako dosud. Obnova má třetí cíl `imageconverter.assets` (revize
= otisk manifestu, data před manifestem, návrat manifestu z ověřené kopie); sloučení je deterministické (stejný
obsah = stejný podklad, kolize ID s jiným obsahem = odvozené ID, kolize názvu = číslo) a přemapuje odkazy profilů
i konceptu. Viz [PRISM_IC_D.md](PRISM_IC_D.md), kap. 3.3–3.5. IC-D7: identitou podkladu je otisk v manifestu,
fyzická kopie se ověřuje zvlášť; kandidát obnovy nese data všech podkladů, které výsledek přebírá ze zálohy, takže
chybějící nebo poškozenou místní kopii (i poškozenou až po náhledu) obnova nahradí bez změny identity a náhled to
uvádí; nelze-li kopii nahradit, obnova se vrátí. Import obyčejného exportu profilu s odkazem na chybějící podklad je
odmítnut (kap. 6).

Doplnění IC-E6 (9. 12. 2026): pracovní seznam Prismu `Modules\ImageConverter\worklist.json` (formát
`radimhub-imageconverter-worklist` v1, `DocumentFile` s kontrolou revize, striktní čtení, kopie nečitelného dokumentu,
blokace při cizí změně nebo novější verzi) a spravovaná složka stažených zdrojů `downloads\` jsou **provozní data**:
standardní záloha ani obnova Prismu je nepřenáší (adaptér vybírá jen `workspace.json`, knihovnu profilů a podklady;
payload 3 beze změny, ověřeno testem). Seznam nese jen metadata a cesty, žádná obrazová data ani citlivé části adres.
Zápisy seznamu běží na pozadí přes sdílenou bránu obnovy (ne přes reentrantní bránu modulu), během zmrazení kvůli
obnově se odkládají. Viz [PRISM_IC_E.md](PRISM_IC_E.md), kap. 3.4.
IC-E6.1: formát seznamu 2 přidává evidenci souborů, které Prism sám stáhl (cesta, svazek, ID souboru, délka); úklid
`downloads\` maže jen tyto soubory, a to jen nad právě publikovanou revizí seznamu pod sdílenou bránou obnovy. Obnova
zálohy tak nemůže proběhnout uprostřed úklidu a soubory bez záznamu (včetně souborů nečitelného seznamu) se nemažou.
IC-E6.2: formát 3 přidává do evidence SHA-256 obsahu; maže se jen soubor s úplným důkazem, jehož obsah se ověří přes
chráněný handle (po vzoru `LocalBackupFile`). Záznamy formátu 2 bez hashe nikdy nic nesmažou.
Doplnění IC-E8 (9. 12. 2026, souhrn IC-E3 a IC-E5): profil Prismu má volitelné `Output.Naming` (šablona názvu výstupu, počátek a počet číslic); výchozí šablona `{Name}` se neukládá, takže profil bez šablony zůstává bajtově stejný a čitelný starším sestavením, profil se šablonou starší sestavení odmítne (nic nepřepíše). Vestavěné předvolby (Produktová fotografie, Energetický štítek) nejsou profily: mění jen pracovní nastavení, nic neukládají do knihovny profilů ani do zálohy, dokud uživatel výslovně neuloží profil.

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

### SPB-07D.1 Audit XML Feed Exploreru a návrh k review

Uživatel uzavřel SPB-07C po schválení integrace `ce45086`. Zadání D1 je audit katalogu v14 a návrh přenosného modelu, včetně zachování místních dat, obnovovacího protokolu a napojení zapisovačů. Implementace D2–D5 navazuje až po společném architektonickém review. Produkční obnova a automatické zálohy jsou součástí SPB-07E.

#### Stav ověřený ve zdrojovém kódu

| Oblast | Zjištění v `ce45086` |
|---|---|
| Katalog a registrace | `library/feed.db` používá `application_id=0x52484642`, schéma 14 a WAL. Konstruktor `FeedCatalog` může databázi založit, migrovat nebo změnit její provozní režim. `Feeds` mísí definici s místní revizí, posledním úspěchem, stavem a snapshotem. `FeedSources` mají globálně unikátní ID a pořadí unikátní v rámci feedu. Členství je samostatná vazba `FeedGroupMembers`. [Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) |
| Stávající výměna konfigurace | `FeedCatalog.Export/Import` přenáší feedy, skupiny, kategorie, revize a volitelně politiky či historii. Export zdrojů odstraňuje `SecretId`, ale používá celý typ `Source`. Export revizí používá celý typ `MappingRevision` včetně místního potvrzení a důkazu. Tento tok nesestavuje úplný graf sémantických polí, klíčů a workspace a import zapisuje skupiny a feedy přímo. Pro RH-050 se využijí doménové validátory a transakční pomocné metody pro jednotlivé typy. [Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [Mapování](../src/RadimHub.XmlFeeds/MappingCatalog.cs) |
| Sémantika a mapování | `SemanticCategories` používá textový klíč a rozlišuje vestavěné kategorie. Skupiny a pole schématu mají GUID, aktivní klíč pole je unikátní s `COLLATE NOCASE`. `Previous` je reference uvnitř JSON. Profil patří jednomu feedu a číslo revize je unikátní uvnitř profilu. `MappingRecordKeys` je samostatná tabulka. Chybějící řádek může dědit klíče z politiky odkazující na tuto revizi, uložené prázdné pole znamená výslovně žádný klíč. Individuální export mapování používá formát v4 při explicitním `Overflow`, vyžaduje existující definice polí a může odmítnout staré samostatné vazby C/C1. [Sémantika](../src/RadimHub.XmlFeeds/SemanticSchema.cs) · [Editor a formát mapování](../src/RadimHub.XmlFeeds/MappingEditorCatalog.cs) |
| Politiky a místní stav | `UpdatePolicies` ukládá režim a výběr indexu, revizi, pole a klíče, spouštěče, intervaly, strategie, limity a retenci. `SaveAttempt`, příznaky revize, generační stavy, připnutí a časové údaje akvizice patří konkrétní instalaci. `ConfigureFeed` vyžaduje potvrzenou sémantickou revizi a může uložit DPAPI obálku. Obnova potřebuje samostatnou cestu pro uložení platné autorské konfigurace čekající na místní potvrzení. [Politiky](../src/RadimHub.XmlFeeds/UpdatePolicy.cs) · [Registrace](../src/RadimHub.XmlFeeds/LibraryCatalog.cs) |
| Předvolby a rozložení | `workspace.json` čte schémata 1 a 2 a ukládá 2. Limit je 512 KiB. Vedle sekce, skupiny a vyhledávacích předvoleb uchovává rozložení, pracovní feed, analytické volby a knihovny předvoleb. `ExplorerWorkspace` odkládá zápis a řetězí ukládání. Výsledky relací, cesty otevřených vstupů a konkrétní generace z pracovních dialogů nejsou přenositelnými předvolbami. [Úložiště](../src/Modules/XmlFeedExplorer/ExplorerSettings.cs) · [Rozložení](../src/Modules/XmlFeedExplorer/ExplorerLayout.cs) · [Analytické předvolby](../src/Modules/XmlFeedExplorer/QualitySection.cs) · [Ukládání](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) |
| Historie a odvozená data | `FeedGenerations` přímo odkazují na feed, akvizici, snapshot a mapovací revizi. Smazání feedu může kaskádovat do profilů, akvizic, pokusů a strukturální historie, nebo selhat na FK generace. Vyřazení revize má dopad i na srovnání a pozorování. Část dat je propojená přes JSON a přírůstkové generace sdílejí těla přes `GenerationOrigins` a `Records.bodyG/bodyOrdinal`. Schéma 13 přidalo `StructureValueLengths`, v14 přibyly `IndexOmittedValues` a `GenerationValueOverflow`. [Generace](../src/RadimHub.XmlFeeds/IndexCatalog.cs) · [Přírůstkový index](../src/RadimHub.XmlFeeds/UpdateCatalog.cs) · [Historie pozorování](../src/RadimHub.XmlFeeds/ObservationHistory.cs) · [Délky](../src/RadimHub.XmlFeeds/StructureValueLengthCatalog.cs) · [Vynechání](../src/RadimHub.XmlFeeds/IndexOverflowCatalog.cs) |

#### Přenosný JSON pro komponentu XmlFeedExplorer

Návrh používá stávající obálku `radimhub-backup` v1 s `id` odpovídajícím `BackupComponentIds.XmlFeedExplorer` a `payloadVersion=1`. Tato verze je nezávislá na katalogu v14, schématu workspace, individuálním mapování v1–v4 a verzích komponent. Payload má povinné části `catalog` a `workspace`. Každá obsahuje `state` s hodnotou `absent` nebo `present`. Při `absent` nemá část žádný obsah a sama o sobě nedovolí vyprázdnit existující cílové úložiště. Při `present` přenáší ucelený obsah včetně prázdných kolekcí a výslovně nulových voleb. Poškozená, neznámá nebo neúplná část se odmítne.

| Část | Přesný obsah a odkazy |
|---|---|
| `catalog.groups`, `catalog.feeds` | ID, jméno skupiny, konfigurace feedu `Name`, `Description`, `Enabled`, `Fallback`, `UpdateIntervalMinutes`, členství jako ID skupin. `sources` je uspořádaný seznam s ID, druhem, přenositelným umístěním nebo požadavkem na lokální doplnění, druhem archivu, položkou archivu, maskou, směrem výběru souboru a informací o potřebě autentizace či neveřejného doplňku. Příslušnost zdroje plyne z rodiče, pořadí z pozice v seznamu. |
| `catalog.semanticSchema` | Uživatelské kategorie s klíčem, názvem a aliasy. Odkazy na vestavěné kategorie se ověří proti cíli. Skupiny schématu nesou ID, jméno a pořadí. Pole nesou ID, skupinu, klíč, názvy, popis, kategorii, typ, jednotku, `PhysicalTarget`, příznaky povinnosti a násobnosti, aliasy, pořadí, archivaci a `Previous`. Zahrnou se i archivovaní předchůdci. Stav nabídnutí továrního schématu je místní UI údaj. Při neprázdném obnoveném schématu se na cíli potlačí nabídka založení továrního schématu. |
| `catalog.mappingProfiles` | ID profilu a jeho feedu. Autorské revize mají vlastní ID, číslo, datum vytvoření a plán s cestou záznamu, jmennými prostory, pořadím vazeb a parametrů. Každá vazba nese své ID nebo odkaz na sémantické pole, název, selektor, typ, kategorii, povinnost, násobnost, režim čtení textu, kulturu, oddělovač, pořadí transformací, jednotky a pravidla jejich normalizace, `Minimum`, `Maximum`, `ValueLimit`, `CountLimit` a volitelný `Overflow`. Vnořené parametry mají vlastní nastavení vazby, jednotku, volbu vynechání prázdného výsledku a srovnávací klíč. Přesný seznam se uzavře proti typům `MappingPlan`, `MappingField`, `ProductParameter` a `UnitNormalization` a test klasifikace zachytí jejich nové vlastnosti. Potvrzení, důkaz náhledu, snapshot a výsledky workeru zůstávají místní. |
| `catalog.mappingProfiles[].revisions[].recordKeys` | Uspořádaných nejvýše osm unikátních ID polí téže revize. `null` znamená chybějící řádek a dědění výhradně podle současného pravidla kompatibility. `[]` je přítomný prázdný řádek. Brát v úvahu i explicitní `KeyFields` politiky. Každá efektivní identifikační vazba musí projít doménovou validací. |
| `catalog.updatePolicies` | Nejvýše jedna explicitně uložená politika pro feed včetně `IndexDefinition`, režimu `Structural/Selective/Semantic/Full`, cesty a výběru polí, klíčů, trigramu, odkazované revize, triggerů, `Automatic`, intervalů, limitů, retry, strategie a retence. Absence zachová stávající doménovou výchozí politiku. Přenáší se požadovaná konfigurace a místní aktivace se odvozuje až z ověření zdroje, revize a prostředí. |
| `workspace.preferences`, `workspace.layout` | Sekce, volba skupiny, `SearchPreferences`, pracovní a preferovaný feed, rozsah aktualizace, nastavení porovnání, kvality a duplicit, pravidla kvality, filtr struktury, předvolby historie a časové osy. Rozložení zahrnuje panely, tabulky, velikost stránky, režimy stromu, verzi rozložení mapování a skrytí namapovaných položek. Jméno `WorkingFeed` se odvodí podle cílového ID. Při importu schématu workspace 1 se chybějící rozložení řeší jako verze 1, při zápisu platí limity a známé klíče workspace 2. |
| `workspace.enrichmentPresets`, `workspace.exportProfiles`, `workspace.imageProfiles` | Uložené předvolby obohacení a knihovny `ExportProfile` a `ProductImageProfile` s ID a názvem. Přenáší se filtrovaná konfigurace výstupů, pojmenování, zpracování obrázků a číselné limity, včetně deklarovaných vazeb na pole a feedy. Sloupce exportu mají typ klíče podle zdroje, například pevný klíč, sémantické GUID, kanonická XML cesta nebo pozice vstupního sloupce. `AllowPublicHttp` obrazového profilu vyžaduje místní nové potvrzení. Systémový či uživatelský výstupní adresář se přenáší jen tam, kde je skutečně součástí uloženého typu. Aktuální výběr výstupu v dialogu se nepřenáší. |

`ValueLimit` a všechny kontroly délky mapovaných hodnot zůstávají v jednotkách UTF-16. `Overflow=null` zachovává dosavadní význam Stop bez přepisování na explicitní hodnotu. Zachová se i výslovný Stop a Omit, pořadí transformací a nastavení normalizace jednotek včetně zdrojů jednotky a podmínek fallbacku. Omit na povinném nebo efektivním klíčovém poli, včetně výběru klíčů v politice, se odmítne. Pro starší autorské revize s vlastními vazbami se jejich ID eviduje jako samostatná vazba v rámci profilu. Validace odliší tuto vazbu od chybějícího sémantického pole a ze samotného shodného jména pole neodvodí význam. Autorský obsah a canonical fingerprint stávajících revizí zůstanou beze změny. Pro plán obnovy vznikne samostatná kanonická reprezentace, která třídí množiny a klíče objektu, zachovává pořadí tam, kde má význam, a rozlišuje absenci, null a prázdný seznam. [Typy mapování](../src/RadimHub.XmlProcessing/Mapping.cs) · [Jednotky](../src/RadimHub.XmlProcessing/UnitNormalization.cs) · [Klíče a důkaz](../src/RadimHub.XmlFeeds/MappingEditorCatalog.cs)

Export bez výběru zahrne celou XML komponentu. Pokud se později přidá výběr feedů, export zobrazí rozšíření výběru o tranzitivní uzávěr, včetně případů, kdy pojmenovaná předvolba odkazuje na další feedy. Úplná globální obnova nevyžaduje zadáním selekci uvnitř komponenty. Každý export čte schválenou projekci v jedné odložené čtecí transakci katalogu a konzistentní snímek uloženého workspace. Společná krátká zábrana konfiguračního zápisu zajistí konzistentní dvojici, nebo se obě revize po čtení ověří a při změně se export omezeně zopakuje. Vznik kandidáta ani export nesmí volat konstruktor zakládající katalog, plánovač, zjištění DNS nebo validaci existence zdroje. Neotevřený modul se obslouží bez UI a bez vytváření souborů. D2 ověří čtení s WAL a read-only otevření včetně podmínek přístupu k sidecarům. [Limity obálky](../src/RadimHub.Backup/BackupFormat.cs)

Globální obálka omezuje dokument na 64 MiB a payload jedné komponenty na 32 MiB při hloubce 48. Návrh pro katalog má vlastní limit 4 MiB v UTF-8 jako výchozí hranici k ověření v D2. Přebírá se limit workspace 512 KiB, nejvýše 256 skupin a 2 048 polí sémantického schématu, 64 zdrojů na feed, 1 024 skupin v členství feedu, 64 exportních profilů, 32 obrazových profilů, 64 předvoleb obohacení, limit pravidel kvality 128 KiB a limity doménových validátorů včetně IPC. D2 kvalifikuje rozpočty počtu feedů a revizí, velikosti pole, času a paměti před úplným načtením kandidáta. Překročení limitu odmítne celý export komponenty s kódem a označením dotčeného rozsahu.

#### Soukromí, přemapování a místní potvrzení

- Přenosný payload vzniká z výslovného seznamu vlastností. Vylučuje snapshoty a jejich odkazy, akvizice, provozní stavy a historii, potvrzení a důkazy mapování, validátory zdrojů, generace, hodnoty, FTS, měření délek, evidenci vynechání, piny, work journal, uložené obrázky, exportované soubory, analytické relace a pracovní výstupy. Secret vault, `SecretId`, přihlašovací údaje, místní seznam povolených IP, DNS/UNC schválení a potvrzení HTTP či přesměrování zůstávají lokální.
- Pro HTTP/HTTPS platí výslovně povolená přenositelná podoba bez userinfo, neveřejné query, fragmentu a tokenu v cestě. Query se v první verzi ponechá místní celá. Úseky URL mohou nést tajné údaje i bez těchto znaků. Přenos veřejné cesty proto vyžaduje výslovné označení veřejné části nebo ověřený doménový validátor, heuristika sama k automatickému vydání nestačí. Kde bezpečnou hodnotu nelze vyjádřit, zůstane typ zdroje, ID, pozice a požadavek na ruční doplnění. HTTP, privátní síť a přesun sítě jsou požadavky k místnímu schválení. Použitelná konfigurace zdroje vznikne po doplnění skutečné adresy a schválení v modulu. Nepoužije se smyšlená URL ani odhadovaná náhradní cesta.
- Přenositelnost se kontroluje i u názvů, popisů, aliasů, XML selektorů a namespace, transformací včetně literalů, názvů exportních sloupců, šablon názvů, pravidel kvality a textů předvoleb. Využít pravidla individuálního exportu a doplnit chybějící kontrolu vlastností. Významový údaj s nepřenositelnou závislostí vyvolá explicitní odmítnutí exportu dotčené komponenty nebo viditelný požadavek na lokální doplnění, pokud má pole takový stav v modelu. Hláška pracuje s typem položky a ID, bez původní hodnoty.
- `PathRemapper` pracuje jen s typovanými absolutními Windows cestami File/Folder a deklarovanými cílovými cestami z uložených předvoleb. Vyhraje nejdelší společný prefix po segmentech, explicitní výjimka má přednost. UNC nebo cesta, která může být mapovaná, vyžaduje lokální kontrolu. Validace náhledu je čistě lexikální, blokuje přechody, zařízení a ADS, cíle uvnitř místních úložišť RadimHubu a zdrojové složky, které by je podle masky mohly procházet. Skutečná identita, přesměrování a přípustnost se znovu ověří při místním schválení či použití. Náhled žádný cíl neotevírá. URL, jmenné prostory, XML cesty a relativní názvy položek archivu zůstávají mimo přemapování souborových cest. [Přemapování](../src/RadimHub.Restore/PathRemapper.cs) · [Pravidla zdrojů](../src/RadimHub.XmlFeeds/Models.cs)
- Nový, změněný, přemapovaný nebo neúplný zdroj čeká na lokální schválení. Předpokládanou adresu, autentizaci, schválení a uložení do trezoru nastaví až doménová akce. Lokální tajný odkaz a schválení smí zůstat jen u původního zdroje, který plán skutečně zachovává beze změny včetně jeho příslušnosti k feedu a plné místní konfigurace. Shoda redigovaných hodnot sama neprokazuje shodu zdrojů. Nový nebo změněný zdroj při uložení nemá původní validátor ani tajný odkaz. Úklid nereferencovaných obálek se odloží za potvrzenou obnovu a vypršení potřeby bodu návratu.
- U importované politiky zůstává původní plán jako požadavek. Import ani restart při nedořešeném zdroji, nové mapovací revizi nebo nepotvrzené politice nespustí watchery, intervalové či startovní aktualizace, fallback, indexaci ani retenci. Nový či změněný zdroj se nesmí tiše přeskočit ve prospěch jiného zdroje. D4 navrhne místní stav pro neúplný zdroj a pozastavenou politiku, který umožní zachovat původní ID a pořadí bez porušení validátorů použitelných zdrojů. Samostatnou pozastavenou konfiguraci lze po lokálním doplnění převést na platný `Source`. Tento stav zůstane lokálním rozhodnutím a na jiném počítači se znovu odvodí z přenosné definice.

#### Identita, uzávěr a konflikty

1. Identitu určuje druh položky a její stabilní ID. Klíče kategorií mají vlastní prostor, u položek v profilu nebo vazeb platí i doménový rodič. Jméno je zobrazení a případná podmínka unikátnosti. Feed ani skupina se podle stejného jména automaticky nespojí. U sémantických klíčů respektovat právě aktivní unikátní klíč podle SQLite NOCASE, u pojmenovaných knihoven pravidla jejich rodiny. Pro ID i klíče se vyhodnotí kolize před i po remapu.
2. Uzávěr tvoří členství feed–skupina, zdroj–feed, profil–feed, revize–profil, pole–skupina/kategorie/předchůdce, vazby–pole, klíče–vazby a politika–feed/revize/pole. Zahrne všechny odkazy uložené v předvolbách, včetně `FeedScope`, pracovního feedu, referenčních feedů, pořadí zdrojů obohacení, významů cenových polí, identifikátorů historie, pravidel kvality, výběrů a profilových sloupců. Reference na sémantické starší pole zůstane na původním ID, přechod na nástupce je explicitní změna významu. Předchůdci musí tvořit acyklický řetězec. Klíč sloupce se přemapuje jen podle jeho typu a zdroje. Pozice v tabulce ani XML cesta se podle podobnosti GUID nepřepisuje.
3. Explicitně volitelná preference může po schválení přejít na neutrální výchozí volbu, například prázdný pracovní feed. Chybějící povinnou vazbu v mapování, politice, klíči nebo pojmenované předvolbě nelze takto vyřešit. Vyžaduje doplnění, doménově přípustné přesměrování nebo výslovné vynechání celé závislé položky s novým uzávěrem. Prázdný ruční rozsah se nesmí změnit na `All`. Kandidát se přepočte od začátku po každém rozhodnutí. Cizí i lokální volitelné odkazy se kontrolují proti výslednému katalogu.
4. Při sloučení jsou shodné ID, rodič a kanonický obsah beze změny. Nové položky zachovají ID i významové pořadí. Shodné ID s jiným obsahem je konflikt. Nabídnout ponechat místní, výslovně převzít dovolená editovatelná pole, přejmenovat při kolizi jména nebo zkopírovat s explicitně zvoleným novým ID. Retarget dovolí jen ověřený stejný typ a význam. Místní obsah a jeho reference se nepřepisují při kopírování příchozího grafu. Konflikt rodiče zdroje/profilu nebo čísla revize vyvolá volbu, nikdy skrytý přesun či přečíslování existující revize.
5. Změnu autorské revize pod existujícím ID plán odmítne. Nabídne zachování nebo novou revizi s novým ID a volným číslem, případně kopii profilu a feedu s potřebnou přemapovanou částí grafu. Stejná revize s přesně shodným plánem, klíči, kontextem zdroje a významem polí smí zachovat původní místní potvrzení jen po ověření, že lokální důkaz pořád platí. Cizí nebo přemapovaná revize začíná bez potvrzení. Obdobně se význam sémantického pole používaného historií ani indexem nemění pod stejným ID, pro změnu vznikne nový nástupce a historická definice zůstane. Změnu prezentace má náhled samostatně.
6. Volby pro kopii a čísla nových revizí musí být reprodukovatelné při opakovaném náhledu. Použít stabilní ID ze zvolené operace `CopyIncoming` a předem rozdělit kolidující čísla v deterministickém pořadí, bez přidělování při aplikaci. Uzavřenou mapu ID aplikovat jen na skutečně nové nebo výslovně převzaté položky. Opakování stejného importu se stejnými volbami nesmí vytvořit duplicity. Konflikty a klíče se pojmenují po druhu a ID, při více konfliktech stejné položky se využije `RelatedId` nebo se rozšíří klíč plánu.

`RestorePlanner` dnes volá každý `IRestoreTarget.Plan` samostatně s jeho vlastními volbami. Výpočet katalogu a workspace vyžaduje tentýž uzavřený plán, mapu ID i revize. Doporučené rozšíření D3 je volitelný komponentový plánovač, který z jednoho náhledu a všech voleb sestaví dvě neměnné projekce pro standardní cíle katalogu a workspace. Společný výsledek prochází existující vazbou na hash vstupu, volby, obě původní revize a oba kandidáty. Před aplikací se obě součásti znovu zkontrolují. Pořadí kroků katalog před workspace a rollback v opačném pořadí využijí stabilní lokální ID cílů. Žurnál koordinátoru nadále eviduje dva fyzické cíle. U nezměněného cíle platí `ExpectedRevision=Original` a `Apply` pouze ověří předpoklad. Při změně jen ve workspace zůstává revize katalogu podmínkou kvůli referencím. Stávající koordinátor by i pro existující nezměněný cíl vytvořil interní kopii. Případná optimalizace v D3 musí zachovat kontrolu závislé revize pod bránou. [Plánovač](../src/RadimHub.Restore/RestorePlanner.cs) · [Kontrakt cílů](../src/RadimHub.Restore/RestoreTarget.cs)

#### Nahrazení a dopad na místní historii

| Situace | Doporučené chování |
|---|---|
| Přesně shodná konfigurace | Aktualizace prezentace nebo členství ponechá místní historii a generaci. Důkaz a aktivní generace zůstanou, jestliže se nezměnil skutečný zdroj, interpretace, klíč ani indexová definice. Drobné prezentační změny nezpůsobí novou revizi ani zneplatnění důkazu. |
| Změněný zdroj, mapování, klíč nebo indexová definice stávajícího feedu | Zachovat původní akvizice, historii, snapshoty, revize, těla a evidenci generace. Změnit místní stav relevantních zdrojů a politik a zneplatnit dřívější úspěch jako důkaz nové konfigurace. Neprezentovat starý index jako aktuální a nepoužít ho pro přírůstkové znovupoužití pod jinou konfigurací. Původní aktivní generace zůstane dostupná historicky pod původními ID a důkazem. Návrh je přechod do historického stavu s místní ochranou před úklidem, včetně nezbytných snapshotů a sdílených těl. Po ověření může uživatel ochranu uvolnit. Samotná změna politiky retence během obnovy nic nemaže a její aplikace čeká na místní potvrzení. |
| Lokální feed či revize chybí v náhradě | Náhled vyhodnotí FK i vazby v JSON a oporu historie, generací, akvizic, pozorování, napojení na work journal a aktivních nastavení. Odstranění bez místních závislostí se ukáže jako samostatná změna. U závislé identity je první verze nahrazení blokovaná a zobrazí důvod a dotčené souhrnné počty. Uživatel může zvolit bezpečné sloučení. Samostatná funkce archivace či úmyslného odstranění historie je další rozhodnutí. |
| Změna skupiny, sémantického pole nebo předvolby | Lze převzít prezentaci a přesměrovat dovolené odkazy v uzavřeném grafu. Nahrazení předchůdce, použitého pole, mapovací revize nebo aktivního jména nesmí změnit význam historických záznamů, rozvázat přímé FK ani změnit ID historického sloupce. Místní předvolby mimo dotčený rozsah zůstanou, jen jestliže jejich odkazy mají platný cíl. |

Náhled uvádí přidané, změněné, odstraněné a zachované objekty, pozastavení automatizace, potřebu místního potvrzení a rozdíl mezi historickou dostupností a aktuálním indexem. Agregované počty se zjišťují po dávkách nad klíči, bez procházení textů jednotlivých indexovaných hodnot. `Apply` nevykonává akvizici, retenci, znovuindexaci ani fyzický úklid. `RemoveFeed`, `RemoveRegistration` a úklid generací mají jiný účel a nelze je použít jako obecný krok nahrazení. D3 ověří i sdílené snapshoty, kandidátní generace, vyčerpání kapacity a existenci přírůstkových závislostí, než dovolí destruktivní změnu definice.

#### Chráněný bod návratu a transakční důkaz

Přenosný obsah je omezená projekce konfigurace. Interní kopie pro obnovu leží ve spravovaném soukromém kořeni se zabezpečením vlastníka a systému. Pro katalog vznikne konzistentní SQLite kopie přes `BackupDatabase` se zahrnutím potvrzených transakcí z WAL, pro workspace přesné původní bajty nebo doklad absence. Koordinátor provede flush a kontrolu SHA-256 souboru. Adaptér znovu otevře kopii jen pro čtení a ověří `application_id`, schéma, integritu, FK a původní revizi. Preflight posoudí kapacitu pro celý katalog, růst WAL, workspace i dočasné soubory na skutečných svazcích. Kopie může obsahovat místní citlivou konfiguraci, historii a index. Snapshoty a DPAPI obálky se v průběhu operace ponechají na místě pod ochranou proti úklidu. Inventář bodů návratu určí, zda po dokončení ještě některá kopie potřebuje tyto místní závislosti. Rozsah a životnost této ochrany se potvrdí v D4. [Koordinátor](../src/RadimHub.Restore/RestoreCoordinator.cs) · [Syntetický SQLite adaptér](../tests/RadimHub.Restore.Tests/SyntheticTargets.cs)

1. `ReadRevision` a `Plan` otevřou existující katalog bez migrace či inicializace. Revize je projekce spravovaných a přímo dotčených místních dat v kanonickém pořadí, schéma a místní transakční značka. Případná chybějící DB je `RestoreRevision.Missing`. Revize nezahrnuje čas souboru ani nestabilní SQLite `data_version`. Kandidát vytvořený v D3 popisuje cílovou projekci, včetně změn místního stavu a dat závisejících na plánu. Má neměnné ID i čísla, deterministické pořadí a předpoklady o výchozím stavu. `ExpectedRevision(candidate, operationId)` předem vrátí stejný otisk cílové projekce a očekávanou značku. Cílový otisk se musí vypočítat z výsledných dat, uložená značka sama jej nenahrazuje.
2. Doporučená podoba značky je malá lokální tabulka v témže `feed.db`. Nese poslední ID operace a místní trvalý identifikátor poslední transakce. Běžné zapisující transakce přes nové hranice katalogu aktualizují vlastní zápisovou značku ve stejné transakci. Při obnově dostane značka předem známou hodnotu odvozenou z `operationId`. Tak je možné rozlišit i zápis se stejným logickým obsahem. Ověření rozsahu, ceny změny značky při dávkové indexaci a způsobu verzování tabulky je podmínka D4. Doporučuji nové katalogové schéma pro aktivní obnovu, se samostatně schválenou a chráněnou migrací z v14 před obnovou a s read-only exportem v14 v D2. Starší aplikace, která značku a bránu nezná, nemá po migraci zapisovat. Číslo schématu se rozhodne v D4.
3. `Apply` pod výhradní bránou otevře jednu zapisovací transakci, znovu ověří `Original`, zahrne všechny příslušné změny konfigurace a příznaků, zkontroluje výsledný uzávěr, FK a očekávanou projekci, zapíše značku a commitne. Žádný neprůhledný bypass při použití helperu `Use` ani v zápisových transakcích mimo něj. Pro nový katalog se připraví kompletní soubor se značkou mimo aktivní cestu, uzavře se a po ověření se publikuje bez přepsání existujícího cíle. Před publikací zůstává cílový stav chybějící. D4 prokáže trvanlivost přechodu a chování při pádu, včetně dočasných souborů a sidecarů.
4. Po pádu mezi SQLite commitem a zápisem `Applied` odpovídá výsledná revize přesně `ExpectedRevision`. Pád před commitem má revizi `Original`. Jakákoli třetí revize, nevěrohodná identita nebo poškozená či chybějící kopie končí `Blocked`. Pokud žurnál ještě není `Committed` a skutečný stav odpovídá cíli, koordinátor vyvolá rollback v opačném pořadí kroků.
5. Doporučený automatický rollback existující DB obnoví jen změněnou projekci z ověřené chráněné kopie v jediné SQLite zapisovací transakci. Pod stejnou transakcí ověří očekávanou revizi a doménové závislosti, vrátí původní hodnoty i značku a ověří `Original`. Operace musí vyloučit kaskádu na data mimo tuto projekci. Úplná kopie zůstává důkazem a bodem pro ruční zotavení. Při nahrazení celé živé databáze kopií by bylo třeba prokázat i nezměněnost ostatních řádků a vyloučit dalšího zapisovače. Pro původně chybějící soubor se nový katalog odpojí do chráněného umístění na témže svazku a poté se ověří absence. Povolení vyžaduje ověřenou identitu, uzavřená připojení a úplný otisk nového katalogu odvozený z kandidáta včetně schématu a výchozích řádků. Provozní tabulky musí být prázdné a sidecary prokazatelně uzavřené. Při cizí změně, nečekaném objektu nebo nejasném stavu se pokračuje do `Blocked`. [Revize a návrat](../src/RadimHub.Restore/RestoreTarget.cs) · [Obnovovací protokol](../src/RadimHub.Restore/RestoreCoordinator.cs)

#### Inventář zapisovačů a budoucí brána

Audit prohledal `FeedCatalog.Use`, `OpenIndexSession`, konstrukce `Session` a `SqliteConnection`, `BeginTransaction`, příkazy zápisu a přímé `ExecuteNonQuery` v produkčním kódu. Sledovat se musí i SQL uvnitř delegátů předávaných částečným třídám a reakce po skončení úloh.

| Zapisující cesta | Budoucí hranice |
|---|---|
| Otevření katalogu, inicializace, migrace a nastavení WAL v `Catalog.cs`. Start `UpdateScheduler.OpenAsync` získá `updates.lock`, otevře DB handle, zotavuje akvizici, index i pokusy a prochází retenci. Obsahuje i opakované ověřovací otevření v běhu plánovače. | Rozdělit čtecí otevření a měnící otevření. Recovery startuje před těmito činnostmi. Zapisující inicializace a zotavení se řídí bránou a stejným pořadím zámků i při opakovaném otevření. [Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [Plánovač](../src/RadimHub.XmlFeeds/UpdateScheduler.cs) |
| Feedy, skupiny, členství, zdroje, potvrzení, odstranění a historický import `Catalog.cs` a `LibraryCatalog.cs`. `ConfigureFeed` ukládá do `SecretVault` a má úklid po chybě. `SaveUpdatePolicy` mění politiku i revizi feedu. | Jedna zápůjčka pro celou konfigurační publikaci, včetně případného zápisu/úklidu vaultu v běžném editoru. Adaptér obnovy používá výhradní zápůjčku koordinátoru a trezor v průběhu obnovy nemění. [Registrace](../src/RadimHub.XmlFeeds/LibraryCatalog.cs) · [Politiky](../src/RadimHub.XmlFeeds/UpdatePolicy.cs) · [Vault](../src/RadimHub.XmlFeeds/SecretVault.cs) |
| Kategorie, sémantické skupiny a pole, první nabídka a seed, řazení, archivace, import schématu, autorské revize, klíče, potvrzení, odstranění konceptu a `ConfigureSemanticIndex`. | Ohraničit všechny běžné editace, nejen dialogy UI. Pro primární SQLite zápisy využít společný wrapper zapisujících transakcí. Helpery uvnitř stejné transakce podruhé bránu nezískávají. [Schéma](../src/RadimHub.XmlFeeds/SemanticSchema.cs) · [Mapování](../src/RadimHub.XmlFeeds/MappingCatalog.cs) · [Editor](../src/RadimHub.XmlFeeds/MappingEditorCatalog.cs) |
| Akvizice, publikace a zotavení snapshotů, validátory, akviziční a úlohové pokusy, `WorkFiles`, přijmutí/odmítnutí kandidáta, aktivace a provozní údržba. Volají je ruční akce, plánovač, watchery a callbacky. | Udržet invariant mezi registrací pracovního souboru, manipulací se souborem a SQLite publikací. Před obnovou zastavit příjem nové práce, vypnout zdroje požadavků, doběhnout bezpečný úklid a zavřít příslušné handly. Mapování a zrušení nesmí po zmrazení spustit novou akvizici. [Akvizice](../src/RadimHub.XmlFeeds/FeedAcquirer.cs) · [Žurnál souborů](../src/RadimHub.XmlFeeds/WorkJournal.cs) · [Aktualizace](../src/RadimHub.XmlFeeds/FeedUpdates.cs) · [Pokusy](../src/RadimHub.XmlFeeds/UpdatePolicy.cs) |
| Stavba generace a její dávkový `FeedIndex.Writer` mimo `Use`, indexové hodnoty a FTS, měření délek, evidence vynechání, metadata a aktivace generace, náklady a zrušení. `IndexMaintenance` maže indexy a snapshoty a provádí WAL checkpoint mimo běžnou transakční cestu. | Pokrýt přímé dávkové commity a checkpoint včetně pořadí s `IndexWriterLock`. Značka se zapisuje s dávkou, nikoli pro každý řádek. Před obnovou vypustit/generaci korektně ukončit, zastavit retenci a čekat na bezpečnou hranici publikace a uvolnění indexových zámků. [Indexace](../src/RadimHub.XmlFeeds/FeedIndex.cs) · [Generace](../src/RadimHub.XmlFeeds/IndexCatalog.cs) · [Údržba](../src/RadimHub.XmlFeeds/IndexMaintenance.cs) |
| Pozorování struktury, staré a nové rozdíly, ruční značky přezkoumání a záznam naměřených délek. Analýza pro mapování může zapisovat i bez spuštění indexace. | Zahrnout `Observe`, cachované a nově zpracované struktury, `ObservationHistory`, značky přezkoumání a `RecordValueLengths` mezi chráněné zápisy. [Pozorování](../src/RadimHub.XmlFeeds/ObservationHistory.cs) · [Přezkum](../src/RadimHub.XmlFeeds/StructureMonitorQueries.cs) · [Délky](../src/RadimHub.XmlFeeds/StructureValueLengthCatalog.cs) |
| Vyhledávání a historie zakládají a mažou `GenerationPins`. Obnova pinů v `IndexSearch.RenewCore` má vlastní transakci mimo `Use`. Porovnání, kvalita, historie a obohacení drží piny pro své oddělené analytické databáze. | Piny jsou skutečný zápis do katalogu. Zahrnout vznik, propad, obnovu i uvolnění. Při vypouštění zastavit obnovování a před uzavřením brány dokončit uvolnění. Analytické SQLite databáze a viewer v oddělených pracovních složkách se neobnovují. Dokončí se jejich čtení, exporty, pomocné procesy a callbacky, aby po nasazení kandidáta nepracovaly nad starou generací. [Piny](../src/RadimHub.XmlFeeds/IndexSearch.cs) · [Historie](../src/RadimHub.XmlFeeds/HistoryCatalog.cs) · [Analytická úložiště](../src/RadimHub.XmlFeeds/AnalyticalStore.cs) |
| `ExplorerWorkspace` ukládá konfiguraci přes odložený timer, řetěz `_settingsWork` a `ExplorerSettings.Save`. Profilové akce z `ExportCenter`, `ProductImageManager` a `EnrichmentSection` spouštějí tentýž zápis. | Použít společnou bránu a kontrolu revize dokumentu před publikací. Uzavřít timer a vypustit zápisy i profilové a mapovací dialogy. Rozpracované změny vyřešit před potvrzením. Po aplikaci se nesmí provést závěrečný autosave ze staré instance. [Workspace](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) · [Úložiště](../src/Modules/XmlFeedExplorer/ExplorerSettings.cs) |

Pořadí je společná brána, příslušné modulové zámky cíle a nakonec SQLite transakce. Dnes plánovač drží `updates.lock` a otevřený DB handle po celý život, index drží vlastní zámek přes více dávek. Pouhé přidání brány uvnitř `Use` by obracelo pořadí zámků. D4 oddělí koordinační vlastnictví modulu od zápisových zámků nebo přemístí získání brány do vnější operace. Obnova musí použít registrovaný místní cíl, u kterého původní scheduler prokazatelně zavřel koordinační handle i DB handle. Brána se nezískává znovu pod již drženým zámkem. Při asynchronní práci se nepoužije vláknově vázaná zápůjčka `ReentrantWriterGate` přes `await`. Dlouhý síťový nebo CPU krok mimo publikaci nemá monopolizovat globální bránu. Kde několik zápisů a operací se souborem tvoří společnou publikaci, musí být celé toto okno chráněné nebo mít doložitelnou bezpečnou hranici v žurnálu.

`RecoveryLifecycle.ApplyAsync` nastaví `_operating` před zmrazením a `EnterWriter` pak odmítá i zápisy, které potřebuje dokončení existující práce. `ExplorerWorkspace.StopAsync` je jednosměrný shutdown a může ještě flushnout nastavení. `UpdateScheduler.StopAsync` musí dokončit zrušení fronty a uvolnit handly. D5 proto potřebuje oddělit uzavření příjmu nové práce od vypuštění rozpracovaných operací. Nabídnout omezené a auditovatelné dokončení dříve přijatých zápisů před výhradní bránou, s timeoutem, bez možnosti zahájit nový zápis. Při neúspěšném vypuštění se obnova nepoužije. Po ověřeném rollbacku se znovu vytvoří katalog a plánovač a načte workspace, nebo se provede řízený restart. Po commitu a při `Blocked` se stará instance znovu nezapne. Aktivace a skutečné pozastavení produkce patří až do SPB-07E. [Životní cyklus](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Operace modulu](../src/Modules/XmlFeedExplorer/ExplorerOperations.cs)

#### Bloky a rozhodnutí k review

| Blok | Výsledek a akceptace |
|---|---|
| D1 Audit a návrh | Tento dokument a rozhodnutí k modelu, soukromí, nahrazení, změně schématu a zápisovým hranicím. Ověření je statické proti sjednocené větvi. |
| D2 Export | Read-only adaptér pro v14 a workspace 1/2, omezený a deterministický payload, validace uzávěru a privacy fixtures se syntetickými tokeny a cestami. Test exportu neotevřeného modulu, s WAL, s poškozeným a novějším vstupem, včetně prověření rozpočtu držení čtecího snímku. |
| D3 Plán obnovy | Společný čistě čtecí plán katalogu a workspace. Testy celého grafu, klíčů a Overflow, adres a zakázaného přesměrování, všech relevantních konfliktů, opakování a zachování místních důkazů. Nahrazení s blokací historické závislosti a zvlášť bezpečné sloučení. Ověřit volby a invalidaci při změně každého úložiště. |
| D4 Transakční aplikace a rollback | Chráněná kopie, kompatibilní značka, ověřená migrace dle rozhodnutí z D1, transakční cíle a centrální hranice pro zápisy. Injekce pádu před a po potvrzení SQLite, mezi databází a workspace, během návratu, při absenci katalogu, po cizí změně a při zaplnění svazku. Doložit náklady a konzistenci s WAL a uchování historie i indexů. |
| D5 Registrace a integrace | Registrace adaptéru, vypuštění UI, úloh, watcherů, pinů a workerů v izolovaném hostu, řízený restart a ověření, že se po importu nespustí aktualizace ani retence bez lokálního rozhodnutí. Prověřit druhý proces, obsazenost brány a zastaralý editor. Integrace D5 se testuje bez produkčního povolení obnov a plánovače záloh. |

Ke schválení jsou čtyři návrhová rozhodnutí. První verze nahrazení zablokuje odstranění identity s místní historií a ochrání invalidovanou generaci před automatickou retencí. Neúplný či citlivý zdroj se přenese jako položka čekající na lokální doplnění, stejně jako se politiky uchovají před místní aktivací. Katalog a workspace dostanou společný výpočet plánu se dvěma žurnálovanými cíli. Pro aktivní obnovu se schválí lokální transakční značka v nové verzi katalogu, ochrana migrace z v14 a automatický rollback pouze zasažené projekce. Rozdělení D1–D5 tyto kroky odděluje podle jejich závislostí.

### Schválené doplnění pro SPB-07D.2

Uživatel schválil všechna čtyři rozhodnutí a rozdělení D1–D5 z `e78ab90`. D2 dodá pouze přenosný export a validaci. Ověří vymezení vlastností, autorské revize a jejich identitu, implicitní politiku `Overflow=null`, rozdíl stavů `absent`, `null` a prázdných kolekcí, konzistentní čtení obou úložišť, čtení neotevřeného modulu a odmítnutí poškozeného nebo nepodporovaného katalogu. Čtení nevytváří soubory a nekontaktuje zdroje. Ochrana textu vyžaduje víc než heuristickou detekci. Rozpočet 4 MiB pro katalog se zkoumá s úplným payloadem. Jeho překročení nikdy nevede k vynechání části konfigurace.

V dalších blocích musí být ochrana historické generace viditelná a uživatelsky uvolnitelná. Migrace se provede až po ověření chráněné kopie a číslo schématu se určí v D4. Při vypouštění práce se smí dokončit jen dříve přijaté operace. Selhání vypuštění nebo neověřitelný stav zastaví obnovu. Interní body návratu obsahují potenciálně citlivá data a v přenosných zálohách jsou vyloučené.

#### Implementace SPB-07D.2

- `XmlFeedExplorerBackup.Create` dodává adaptér obálky `radimhub-backup` pro komponentu `XmlFeedExplorer` s payloadem v1. Obě povinné části obálky XML používají `state` a při stavu `present` přidávají `data`. Striktní kontrakt vybírá jednotlivé vlastnosti i u vnořených typů a test ověřuje klasifikaci přenositelných a vyloučených vlastností. Revize se čtou v pořadí podle profilu a čísla. Uchovají vlastní ID, autorský plán a stav klíčů. Chybějící řádek klíčů se přenáší jako `null`, explicitně prázdné klíče jako `[]`. Výchozí `Overflow=null` zůstává ve stejné podobě jako v modelu mapování. [Model payloadu](../src/Modules/XmlFeedExplorer/XmlBackupModel.cs) · [Klasifikace](../src/Modules/XmlFeedExplorer/XmlBackupContract.cs) · [Validace](../src/Modules/XmlFeedExplorer/XmlBackupValidation.cs)
- Existující workspace zůstává při čtení otevřený se zákazem zápisu a přejmenování. Katalog se čte v jedné odložené read-only transakci. Při chybějícím workspace se ověřuje jeho absence a stabilita SQLite `data_version` na témže připojení. Otevřený WAL se čte pouze s oběma existujícími sidecary, přičemž SQLite může použít stávající sdílenou paměť k řízení čtenářů. Uzavřený katalog se čte jako `immutable` až po získání hlavního souboru bez přístupu pro zapisovače a kontrole, že WAL, SHM ani žurnál neexistují. Neúplný nebo obsazený stav může export odmítnout. Čtecí cesta vyžaduje místní nepřesměrované úložiště, přesný `application_id`, schéma 14, kontrolu SQLite a FK. Nevyvolává inicializaci modulu ani ověření cílů zdrojů. Workspace se čte ve schématu 1 nebo 2. [Čtení katalogu](../src/RadimHub.XmlFeeds/CatalogBackupRead.cs) · [Pořízení snímku](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs)
- Soukromá konfigurace zdrojů, doklady, oprávnění a provozní metadata jsou mimo DTO. Kde nelze přenést bezpečnou konfiguraci adresy, uloží se `location: null` s typem zdroje, jeho identitou, pořadím a informací potřebnou k lokálnímu doplnění. Potenciálně privátní text mimo povolenou strukturu se odmítne s označením pole. Pro ostatní volné texty, cesty, selektory, jmenné prostory a transformační literály metoda `Review` vrátí lokální seznam ke kontrole a otisk přesných přenositelných dat. Export s textem vyžaduje potvrzený otisk získaný po kontrole, změněný snímek vyžaduje nové potvrzení. Otisk není důkazem, že je libovolný text necitlivý. Volající odpovídá za skutečnou místní kontrolu. Seznam ke kontrole se neukládá na disk a diagnostika nesmí zařazovat jeho hodnoty. Produkční UI a registrace adaptéru patří do D5. [Kontrola textu](../src/Modules/XmlFeedExplorer/XmlBackupContract.cs) · [Adaptér a potvrzení](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs)
- Rozpočet 4 MiB se nevynucuje jako produktový limit. Syntetický katalog o 5 957 288 bajtech UTF-8 prošel exportem se všemi 510 revizemi. Platí limit payloadu obálky 32 MiB a workspace 512 KiB. Čtecí ochrany pro knihovnu odmítnou překročení 64 MiB deklarovaných vstupních definic, 100 000 konfiguračních řádků nebo 15 sekund čtecí fáze. Jde o výchozí technické hranice k dalšímu ověření na větších katalozích s provozními daty. Chyba adaptéra zastaví publikaci celého souboru.
- Release build `RadimHub.slnx` v uzamčeném režimu obnovy balíčků prošel bez chyb a varování. `--settings-xml-export` 9/9, zálohovací obálka `RadimHub.Backup.Tests` 12/12, případ `v6b-policy` pro starší a v4 profily a test verzí/API 1/1. Scénáře pokrývají čtení studeného katalogu i WAL, stejnost souborů modulu, odmítnutí katalogu v12/v13/v15 a poškozeného vstupu, neplatné reference, vlastnosti mimo seznam, citlivé literály a změnu po lokální kontrole. Vizuální a úplné regresní sady se nespouštěly. Etapa mění čtecí API bez produkčního UI a bez vydání.

#### Schválené doplnění pro SPB-07D.2.1

D2.1 ověří vznik katalogu při čtení existujícího workspace a doplní kontextovou kontrolu sémantických polí a starších lokálních vazeb podle feedu a revize. Rozpočet 4 MiB se nezavádí. Dál platí stávající ochranné rozpočty a úplnost přenosu. Výkon `quick_check` a `foreign_key_check` na rozsáhlých provozních katalozích zůstává součástí kvalifikace. D3 čeká na společné uzavření D2.

V D5/E se navrhne bezpečné opakované schvalování přenositelnosti pro automatické zálohy. Povolení musí být místní, konkrétní, odvolatelné a svázané s ověřeným obsahem. Změna přenášených textů, adres, cest, selektorů, literálů nebo pravidel ochrany soukromí musí bez odpovídajícího nového schválení zastavit export XML. Plánovač nesmí vytvářet potvrzení za uživatele ani používat obecnou výjimku z kontroly soukromí. V D5/E se ověří opakovaný běh, změněný obsah, odvolání schválení a diagnostika bez citlivých hodnot. V kvalifikaci se samostatně změří jednotlivé kontroly SQLite, doba držení čtecího snímku, růst WAL a dopad na souběžné zapisovače při velkém katalogu s rozsáhlými odvozenými daty.

- Export znovu ověří absenci katalogu i při existujícím workspace. Vznik katalogu po neúspěšném otevření ukončí pořízení snímku s `XmlBackupSnapshotChanged`. Nový pokus načte vzniklý katalog obvyklou čtecí cestou.
- Každá autorská revize v přenosném JSON výslovně deklaruje `localFieldIds` pro samostatné vazby ze svého plánu. Chybějící definice sémantického pole v payloadu se bez této deklarace nevyloží jako lokální vazba. Deklarace musí odpovídat vazbám v revizi a její ID nesmí kolidovat se sémantickým schématem. U v14 se druh vazby při exportu určuje podle sémantického schématu a plánu, protože katalog samostatný příznak původu neukládá. Samotný katalog v14 tak nedokládá původ pole, jehož definice byla mimo aplikační pravidla odstraněna. Pracovní payload v1 dosud nebyl produkčně vydán. Náhledy z D2 bez povinného seznamu je potřeba vytvořit znovu.
- Politika, klíče a výběr polí se kontrolují proti konkrétnímu feedu a revizi. Vyhledávání nemá uloženou revizi. Lokální vazbu tedy připustí jen při právě jednom vlastníkovi v uloženém rozsahu feedů a skupin přes přenášené revize. Porovnání, historie, kvalita, obohacení a sémantické exportní sloupce odkazují na globální sémantické schéma.
- Cílené Release sestavení `RadimHub.Tests` v uzamčeném režimu prošlo bez chyb a varování. Vybrané testy `--settings-xml-export` prošly 8/8, z toho tři nové scénáře pokrývají vznik katalogu s existujícím workspace, kontext feedu a revize a odmítnutí chybějící nebo zaměněné definice. Zátěžový export nad 4 MiB ani výkonnost SQLite na velkých provozních katalozích se v D2.1 neměřily.

#### Schválený rozsah SPB-07D.3.1

Uživatel uzavřel D1, D2 a D2.1 na `2e2c13b`. D3 je rozdělen do šesti bloků. D3.1 zavádí volitelný společný komponentový plánovač, D3.2 identity, kolize a referenční graf, D3.3 sloučení, D3.4 nahrazení a ochranu historie, D3.5 workspace a přemapování cest a D3.6 finální validaci a integrační ověření.

D3.1 doplní čtecí plánování katalogu a workspace nad společným výchozím snímkem se dvěma cílovými projekcemi pro existující koordinátor. Potvrzovací otisk sváže obě původní revize, oba kandidáty a rozhodnutí uživatele. Kontrola revizí se vztahuje i na cíl, jehož obsah má zůstat stejný. Zachová se pořadí katalog a potom workspace, opačný rollback a způsob plánování ostatních modulů. D3.1 neobsahuje vytvoření či migraci katalogu, zápis obnovovaných dat ani ověřování zdrojů. D3.2 čeká na společné review.

#### Implementace SPB-07D.3.1

- Poskytovatel může přes `ComponentData.AddRestorePlanner` zaregistrovat jeden volitelný `IComponentRestorePlanner` pro svou komponentu. Pro vybranou komponentu se zavolá jednou se všemi rozhodnutími pro její cíle. Poskytovatel pořídí konzistentní snímek obou úložišť jejich čtecím protokolem a z něj sestaví obě projekce včetně původních revizí. `RestorePlanner` ověří deklarované revize proti čtení před a po tomto výpočtu. Tyto kontroly odhalují změnu revize. Konzistentní pořízení snímku zůstává odpovědností poskytovatele.
- Společný neměnný výsledek má právě jednu projekci pro každý registrovaný cíl včetně nezměněných závislostí. Eviduje kandidáty, revize, změny, konflikty a volitelnou kanonickou reprezentaci mapy identit. Konkrétní model mapy určí D3.2. Plánovač odmítne neúplné, duplicitní a cizí projekce, konflikty přiřazené cizímu cíli a nesoulad původních revizí. Potvrzení váže i otisk mapy identit. Vazba na obálku, režim, původní revize, kandidáty a rozhodnutí včetně přemapování používá stávající potvrzovací mechanismus.
- Koordinátor dostane obvyklé samostatné kroky. Pořadí klíčů `xmlfeedexplorer.catalog` a `xmlfeedexplorer.workspace` určuje aplikaci a stávající rollback probíhá obráceně. Před publikací koordinátor kontroluje revize obou kroků, takže změna nezměněné závislosti vyžádá nový náhled. Komponenty bez vlastního plánovače používají dosavadní `IRestoreTarget.Plan`. Výběr složený jen ze samostatných cílů zachovává i strukturu potvrzovacího otisku.
- Kontrakt je ověřený se syntetickým SQLite katalogem a JSON workspace. Konkrétní čtení a projekce obnovy XML Feed Exploreru navážou v D3.2–D3.6. Transakční aplikace a registrace XML adaptéru patří do D4 a D5, produkční aktivace do SPB-07E. [Plánovač](../src/RadimHub.Restore/RestorePlanner.cs) · [Komponentový plán](../src/RadimHub.Restore/ComponentRestorePlan.cs) · [Cílené testy](../tests/RadimHub.Restore.Tests/ComponentPlanningTests.cs)

#### Schválený rozsah SPB-07D.3.2

Uživatel schválil D3.2 3. 12. 2026 po předání práce z Codexu na `5649d62`.

- **Identita kategorií.** Kategorie dostanou deterministické ID odvozené z typu a textového klíče, `ConflictKey` se nerozšiřuje. Algoritmus je stabilní a nezávisí na procesu, platformě ani pořadí položek. Používá jmenný prostor oddělený od běžných GUID. Skutečnou doménovou identitou zůstává původní textový klíč. Kolize odvozených ID se výslovně detekují. Velikost písmen se posuzuje podle skutečných pravidel každého typu, ne jednou globální normalizací.
- **Graf a mapa identit.** Identita lokální vazby zahrnuje vlastníka. Přemapování příchozího grafu nesmí změnit reference ponechaných místních objektů. Shodná přenosná projekce neprokazuje shodnou úplnou místní konfiguraci (zakryté zdroje, místní potvrzení). Kolize po přemapování se validují znovu. Neměnnost autorských revizí má přednost před pohodlným řešením konfliktu.
- **Vlastnictví souborů.** `XmlRestoreMerge.cs` patří D3.3, `XmlRestoreReplace.cs` D3.4, `XmlRestoreWorkspace.cs` D3.5 a sestavení komponentového plánu D3.6. D3.2 připraví samostatná rozhraní a testovací soubory, aby bloky mohly vznikat odděleně. Definuje jejich vstupy a výstupy, ne jejich doménové chování.
- **Hranice.** Souhlas s implementací, commitem a pushem D3.2 do `feature/settings-profiles-backup`. Bez dalších větví a worktree, beze změny `main`, verzí komponent a `artifacts/current/`. D3 zůstává jen pro čtení, produkční obnova a automatické zálohy jsou neaktivní. D3.3 nezačne bez společného review D3.2, na kterém se rozhodne o organizaci D3.3–D3.5.

#### Implementace SPB-07D.3.2

- **Identity.** Položka má druh, uložené ID, případně vlastníka a textový klíč.
  - Kategorie používají ID z SHA-256 nad pevným jmenným prostorem `radimhub.xmlfeedexplorer.restore-identity/v1`, názvem druhu, vlastníkem a klíčem v UTF-8. Výsledek je UUID verze 8 podle RFC 9562, uložená ID jsou verze 4. Rovnost porovnává klíč ordinálně jako SQLite BINARY u `SemanticCategories.key`.
  - Lokální vazba a politika používají v `ConflictKey` ID odvozené z vlastníka, protože holé GUID lokálního pole není mezi profily jedinečné. Workspace je singleton s odvozeným ID.
  - Test porovnává referenční hodnotu spočtenou nezávisle mimo C#. [Identity](../src/Modules/XmlFeedExplorer/XmlRestoreIdentity.cs)
- **Jedinečnost.** Každé omezení nese vlastní pravidlo porovnání. Klíč aktivního pole se porovnává jako SQLite NOCASE, který skládá jen ASCII. Číslo revize se porovnává ordinálně v rámci profilu. Názvy obohacení, exportů (v rámci zdroje a formátu) a obrázkových profilů se porovnávají `OrdinalIgnoreCase` jako v knihovnách workspace. Názvy feedů a skupin jedinečné nejsou.
- **Graf.** Lokální i příchozí strana vzniká stejným kódem z přenosného modelu.
  - Uzel nese kanonický JSON obsahu bez potomků a referencí. U sémantického pole navíc zvlášť význam: klíč, kategorii, typ, jednotku, násobnost, předchůdce a fyzický cíl.
  - Hrany pokrývají členství ve skupině, kategorii, předchůdce, vazby a klíče revize, revizi a pole politiky a preference workspace. Nově přibyla hrana na zdroje feedu, protože zdroj musí zůstat svému feedu.
  - Revize a zdroje se zakrytým stavem nesou důkaz `ProjectionOnly`.
  - Graf odmítne duplicitní identitu, dvě identity se stejným ID v jednom cíli i hranu bez vlastníka. [Graf](../src/Modules/XmlFeedExplorer/XmlRestoreGraph.cs)
- **Mapa identit a analýza.** Analyzátor validuje oba payloady a sestaví grafy. V plánovacím pořadí pak každé příchozí identitě přiřadí stav `Same`, `SameProjection`, `New`, `UseIncoming`, `Copy`, `KeepLocal`, `Excluded` nebo `Unresolved`. [Mapa a analýza](../src/Modules/XmlFeedExplorer/XmlIdentityMap.cs)
  - Přesun vlastněné položky k jinému vlastníkovi ani střet s jiným druhem se stejným ID nikdy neproběhne potichu. Řeší ho jen kopie s novým ID, nebo ponechání místní položky, které příchozí položku vyřadí (`Excluded`). Skupina schématu u pole je prezentace a porovnává se jako obsah.
  - Revizi nelze převzít v žádném režimu. Sémantické pole lze převzít jen při stejném významu. Nahrazení přebírá ostatní změny implicitně, sloučení vyžaduje rozhodnutí.
  - Kopie vyžaduje nové, nepoužité a neodvozené ID, kopie kategorie nový platný klíč. Lokální vazby a politika následují zkopírovaného vlastníka. Příchozí položky odkazující na zkopírovanou položku se přemapují, a tím se mohou od místní verze lišit, například politika zkopírované revize. Pak vyžadují vlastní rozhodnutí.
  - Jedinečnost se po přemapování kontroluje na výsledku podle aktuálního rodiče a pravidla omezení. Nejdřív se uplatní rozhodnutí uživatele, pak se kontrola zopakuje, takže blokuje i kolize nového názvu. Kopie revize a potvrzená kolize čísla dostanou deterministicky další volné číslo v profilu.
  - Povinné reference příchozích položek musí mít ve výsledku cíl. Přesměrovat lze jen na položku stejného druhu. U lokální vazby musí cíl patřit stejnému vlastníkovi. U pole musí mít cíl stejný význam, kromě klíče a předchůdce.
  - Reference místních položek se nepřemapovávají. Při nahrazení se jen kontroluje, zda jejich cíle ve výsledku zůstaly. Nevyřešené volitelné preference workspace předá analýza projekci D3.5.
  - Řetězce předchůdců se po spojení kontrolují na cyklus.
  - Konflikty jsou seřazené a jedinečné. Mapa má kanonickou podobu UTF-8 JSON pro `ComponentRestorePlan.IdentityMap`.
- **Kontrakty D3.3–D3.5.** Společným vstupem jsou `XmlRestoreInput` a `XmlRestoreAnalysis`. Každé rozhraní vrací kandidáta části, změny a vlastní konflikty. Sestavení bajtů, revizí a komponentového plánu patří D3.6. [Kontrakty](../src/Modules/XmlFeedExplorer/XmlRestoreContracts.cs)
  - `IXmlCatalogMerge` patří D3.3.
  - `IXmlCatalogReplace` patří D3.4 a čte závislosti historie přes `IXmlHistoryDependencies`.
  - `IXmlWorkspaceProjection` patří D3.5 a dostává výsledný katalog a `PathRemapper`.
  - Testy D3.3–D3.5 mají připravené prázdné soubory `XmlRestoreMergeTests`, `XmlRestoreReplaceTests` a `XmlRestoreWorkspaceTests`. Sdílejí fixtures `XmlRestoreFixture` a běží pod přepínačem `--settings-xml-restore`. [Testy D3.2](../tests/RadimHub.Tests/XmlRestoreIdentityTests.cs) · [Fixtures](../tests/RadimHub.Tests/XmlRestoreFixtures.cs)
- **Hranice.** D3.2 nevytváří kandidáty, nečte databázi ani soubory, nic nezapisuje a není zapojený do produkce. `ConflictKey` zůstal beze změny.
- **Body ke společnému review:**
  - `KeepLocal` při střetu rodiče nebo druhu znamená vyřazení příchozí položky, nikoli její připojení k místní.
  - Nová hrana feed → zdroj.
  - Vlastní rozhodnutí u příchozích položek, které se přemapováním liší od místních.
  - Kontrola cyklu předchůdců je jen obranná. Změna předchůdce mění význam pole a přesměrovat předchůdce nelze, takže cyklus v současném modelu nevznikne. Vlastní test proto nemá. (Tento předpoklad neplatil. Opravu a test přinesla D3.2.1.)

Uživatel 3. 12. 2026 schválil všechny čtyři body review a rozdělení kontraktů D3.3–D3.5.

#### Schválený rozsah SPB-07D.3.2.1

Před uzavřením D3.2 uživatel zadal krátkou kontrolu pěti bodů:

1. idempotence opakovaného importu po již vytvořené kopii se stejným výsledným ID;
2. rozlišení chybějící (`absent`) a přítomné prázdné části při nahrazení;
3. kontextová platnost přesměrovaných referencí, hlavně příslušnost revize k feedu a profilu;
4. výslovné uvedení resetovaných volitelných referencí v potvrzovaném náhledu;
5. test cyklu předchůdců na kombinovaném grafu, případně doložení invariantu, který cyklus vylučuje.

Body, které přirozeně patří do D3.3–D3.6, se zapíší do příslušného kontraktu a akceptačních kritérií. Stačí cílené testy. Uživatel souhlasí s commitem a pushem D3.2.1. Výstupy v `artifacts/spb-07d3/` zůstávají do uzavření D3. Po D3.2.1 se rozdělí implementace Merge a Replace. Bez nových větví a worktree, beze změny `main`, verzí a `artifacts/current/`.

#### Implementace SPB-07D.3.2.1

Kontrola našla skutečné mezery u bodů 1, 2, 3 a 5. Všechny jsou opravené v analyzátoru a pokryté testy. [Mapa a analýza](../src/Modules/XmlFeedExplorer/XmlIdentityMap.cs) · [Kontrakty](../src/Modules/XmlFeedExplorer/XmlRestoreContracts.cs) · [Testy](../tests/RadimHub.Tests/XmlRestoreIdentityTests.cs)

- **Opakovaný import.**
  - Dříve se opakovaný import se stejnou volbou `CopyIncoming` zablokoval, protože cílové ID už bylo obsazené kopií z prvního importu.
  - Nově se volba přijme, pokud místní položka s tímto ID má stejného rodiče, obsah i reference jako příchozí položka. Obsah se porovnává bez hodnot unikátních klíčů, které kopie mohla změnit: klíče pole, čísla revize a názvu v knihovně. Proto `XmlUniqueKey` nese i název vlastnosti obsahu.
  - Položka pak má stav `Same` nebo `SameProjection` s výsledkem na dřívější kopii. Nic se nepřidá a nové číslo revize se nepřidělí.
  - Liší-li se místní položka, volba se odmítne a konflikt trvá.
- **Chybějící a prázdná část.**
  - Dříve nahrazení odstranilo místní obsah i u části `absent`.
  - Nově se místní obsah chybějící části převezme beze změny i při nahrazení a analýza ji vykazuje v `AbsentTargets`.
  - Přítomná prázdná část je obsah a nahrazení místní část vyprázdní. Odstranění s historií řeší D3.4.
  - Ponechaný workspace se kontroluje proti výslednému katalogu, takže jeho volitelné odkazy na odstraněné položky se objeví jako resety.
- **Kontext referencí.**
  - Přesměrování revize politiky přijme jen revizi z profilu feedu politiky.
  - Po přemapování a přesměrování se navíc kontroluje celý kontext. Revize politiky musí patřit k feedu politiky. Pole politiky a záznamové klíče importované revize musí být v revizi vázané. Importovaný zdroj musí být v seznamu zdrojů svého feedu.
  - Rozhodování se opakuje, dokud se žádný výsledek nezmění, protože feed odkazuje na své zdroje, které se rozhodují až po něm. Pole se rozhodují až po svých předchůdcích. Výsledek položky z předchozího průchodu neovlivní její vlastní cíl. Nestabilní plán by skončil chybou `XmlRestoreUnstablePlan`, ale na žádném testovaném vstupu nenastal.
- **Resety volitelných referencí.** Resety jsou součástí kanonické mapy identit (`resets`), takže je potvrzení váže stejně jako ostatní rozhodnutí. Kontrakt D3.5 ukládá vykázat každý reset jako samostatnou změnu. Kontrakt D3.6 ukládá potvrzovat jen plán, jehož změny všechny resety uvádějí.
- **Cyklus předchůdců.**
  - Předpoklad z D3.2 neplatil. Kopie předchůdce P, ponechání místního G a převzetí F vytvořily cyklus F → P' → G → F. Význam pole se totiž porovnával s původním, nepřemapovaným ID předchůdce.
  - Nově se u pole porovnává i přemapovaná kategorie a linie. Předchůdce, ze kterého se stala kopie, znamená změnu významu.
  - Z toho plyne invariant: položka pod místní identitou má vždy místního předchůdce, takže místní identity vedou jen na místní identity s acyklickými řetězci. Položky s novou identitou kopírují acyklické příchozí řetězce.
  - Kontrola cyklu nyní prochází celý výsledný graf a test ověřuje odmítnutí převzetí i bezcyklický řetězec po kopii.

**Odpovědnosti a akceptační kritéria pro další bloky:**

| Blok | Odpovědnost z D3.2.1 | Akceptační kritérium |
|---|---|---|
| D3.3 Merge | Položka `Same` s výsledkem pod jinou identitou je dřívější kopie, nic se nepřidá. Feed převzatý přes `UseIncoming` může vynechat místní zdroje. Analýza je ve výsledku ponechá a D3.3 rozhodne, zda zůstanou v seznamu, nebo vznikne konflikt. | Druhý import stejného souboru se stejnými volbami nevytvoří žádnou změnu. Místní zdroj nezmizí bez výslovné volby. |
| D3.4 Replace | Při `absent` katalogu vrátí místní katalog beze změny (`incoming` je null). Přítomný prázdný katalog odstraní vše neponechané, s ochranou historie přes `IXmlHistoryDependencies`. | Chybějící část nikdy nevyprázdní úložiště. Odstranění položky s historií je konflikt. |
| D3.5 Workspace | Každý reset z `OptionalReferences` převede na neutrální hodnotu a vykáže jako změnu `Changed` s preferencí a původním cílem. Ruční rozsah se nikdy nezmění na `All`. Při `absent` workspace vrátí místní workspace jen s těmito resety. | Počet a obsah vykázaných resetů odpovídá `Map.Resets`. Žádný reset není tichý. |
| D3.6 Plán | Potvrdí jen plán bez konfliktů analýzy i projekcí, jehož změny pokrývají všechny resety, a váže mapu identit včetně `resets`. | Změna resetů nebo rozhodnutí změní otisk potvrzení. Náhled resety vypisuje. |

#### Schválený rozsah SPB-07D.3.3

Uživatel 4. 12. 2026 uzavřel D3.2 a D3.2.1 na `dd52533` a zadal D3.3: bezpečné sloučení přenosné konfigurace katalogu XML Feed Exploreru s místní konfigurací. Sloučení staví na referenčním grafu, mapě identit a kontraktu `IXmlCatalogMerge` bez paralelní infrastruktury. Rozsah tvoří `XmlRestoreMerge.cs` a `XmlRestoreMergeTests.cs`.

- **Pravidla sloučení.**
  - Sloučení nemaže místní objekty ani provozní data.
  - Nové objekty si zachovají identitu, pokud není nutné schválené přemapování.
  - Skutečně shodné objekty se nemění.
  - Platí všechna potvrzená rozhodnutí a mapa identit.
  - Ponechané místní objekty si zachovají vlastní reference.
  - Autorské revize zůstávají neměnné.
  - Zachová se význam `Overflow=null`, výslovného Stop a Omit, pořadí transformací, jednotky i klíče.
  - Opakovaný import se stejnými rozhodnutími nevytvoří duplicity ani další revize.
  - Chybějící část zálohy nezmění místní katalog.
- **Zdroje feedů.**
  - Sloučení ve výchozím stavu nemaže místní zdroje, které příchozí konfigurace neobsahuje.
  - Převzatý feed má příchozí zdroje v potvrzeném pořadí a zbývající místní zdroje za nimi ve svém relativním pořadí.
  - Výsledné pořadí musí být v náhledu.
  - Pokud změna pořadí ovlivní prioritu zdrojů nebo chování fallbacku, vyžaduje výslovné rozhodnutí.
  - Žádný zdroj nesmí být potichu odstraněn ani přesunut k jinému feedu.
- **Místní stav a bezpečnost.**
  - Shodná přenosná projekce sama neprokazuje shodu úplné místní konfigurace.
  - Nové, změněné a přemapované zdroje čekají na místní doplnění nebo potvrzení.
  - Místní důkazy a oprávnění zůstávají jen při prokazatelné shodě.
  - Nové ani změněné politiky nesmějí automaticky zapnout aktualizace, indexaci ani retenci.
  - Rozhodnutí, která vyžadují místní údaje mimo přenosný model, se nepředstírají. Vznikne pro ně podmínka pro D4.
- **Ověření.**
  - Cílené testy pokryjí:
    - prázdný a existující katalog;
    - shodné a nové objekty;
    - volby `KeepLocal`, `UseIncoming` a `CopyIncoming`;
    - přemapování celého závislého grafu;
    - zachování místních zdrojů a jejich pořadí;
    - konflikty priority a fallbacku;
    - neměnnost revizí a zachování místních referencí;
    - opakovaný import;
    - platnost výsledných politik, klíčů a mapování.
  - Výsledná projekce musí projít doménovou validací.
  - Změnu společného kontraktu D3.2.1 je nutné zdůvodnit a pokrýt cílenými regresními testy.
- **Hranice.**
  - D3.3 zůstává jen pro čtení: žádné migrace, zápisy do katalogu, skutečné změny indexů ani fyzický úklid.
  - Uživatel souhlasí se samostatným commitem SPB-07D.3.3 a jeho pushem do `feature/settings-profiles-backup`.
  - D3.4 začne po společném review.
  - `main`, verze komponent a `artifacts/current/` se nemění.
  - Produkční obnova a automatické zálohy zůstávají neaktivní.

#### Implementace SPB-07D.3.3

[Sloučení](../src/Modules/XmlFeedExplorer/XmlRestoreMerge.cs) · [Kontrakty](../src/Modules/XmlFeedExplorer/XmlRestoreContracts.cs) · [Testy](../tests/RadimHub.Tests/XmlRestoreMergeTests.cs)

- **Sloučení.** `XmlRestoreMerge` sestaví kandidáta z místního katalogu, příchozí části a analýzy D3.2 a nic neotevírá ani nezapisuje.
  - Vstupní podmínky: přijme jen analýzu v režimu sloučení bez konfliktů katalogu a jen části, ze kterých analýza vznikla. Ostatní vstupy odmítne s kódy `XmlRestoreMergeMode`, `XmlRestoreMergeBlocked` a `XmlRestoreMergeMismatch`.
  - Místní položky zůstávají na svém místě beze změny včetně referencí.
  - Nové a kopírované položky dostanou identitu, klíč a číslo revize z mapy identit. Mění se jen jejich reference, a to podle mapy a potvrzených přesměrování. Ostatní nastavení vazeb zůstává autorské: `Overflow=null`, Stop, Omit, pořadí transformací, jednotky, limity i klíče.
  - Převzatá položka nahradí místní položku na jejím místě pod stejnou identitou.
  - Shodné položky a dřívější kopie nic nepřidají. Revize jsou v profilu seřazené podle čísla.
  - Při `absent` katalogu vrátí místní katalog beze změny. Pokud místní katalog chybí, kandidát je `null` a žádný katalog nevznikne.
- **Zdroje feedů.**
  - Převzatý feed má příchozí zdroje v potvrzeném pořadí a za nimi místní zdroje, které příchozí feed vynechal, v jejich relativním pořadí.
  - Ponechaný zdroj vyžaduje výslovné rozhodnutí, pokud mění chování: s fallbackem se stane dalším záložním zdrojem, nebo se změní relativní pořadí místních zdrojů.
  - Rozhodnutí se zadává pro každý ponechaný zdroj jako konflikt `Reference` feedu se souvisejícím zdrojem. Jedinou platnou volbou je `KeepLocal`, tedy ponechat zdroj v uvedeném pořadí. Kdo chce místní feed beze změny, zvolí `KeepLocal` u identity feedu.
  - Bez fallbacku a se zachovaným pořadím se ponechaný zdroj nikdy nezkouší, proto rozhodnutí nevyžaduje.
  - Náhled dostane `SourceOrders`: pro každý feed se změněným pořadím nebo s ponechanými zdroji pořadí před a po a seznam ponechaných zdrojů.
  - Feed nad 64 zdrojů je konflikt feedu.
  - Kontrola invariantu ověří, že každý místní zdroj zůstal ve svém feedu a každý zdroj je uvedený právě jednou.
- **Místní stav a podmínky pro D4.** Přenosný kandidát místní stav nenese, proto projekce vrací `Requirements` s druhy:
  - `SourceCompletion`: nový, zkopírovaný nebo změněný zdroj čeká na adresu, autentizaci a schválení a nesmí se potichu přeskočit.
  - `FeedEvidence`: změněná akviziční konfigurace existujícího feedu (zdroje, pořadí, fallback, povolení, interval). Dřívější úspěch není důkazem nové konfigurace.
  - `RevisionConfirmation`: nová nebo zkopírovaná revize začíná nepotvrzená.
  - `EvidenceVerification`: ponechaná místní revize, jejíž kontext se změnil (zdroje feedu nebo definice vázaného pole). Místní potvrzení zůstane jen po novém ověření.
  - `PolicyActivation`: nová nebo změněná politika feedu, i výchozí doménová, nebo politika závislá na předchozích bodech. Do místní aktivace se nespustí watchery, aktualizace podle intervalu ani při startu, fallback, indexace ani retence. Požadovaná konfigurace politiky zůstává v kandidátovi beze změny.

  Místní položky, které sloučení nemění, si ponechávají místní stav, i když se shodují jen v přenosné projekci (`SameProjection`). Příchozí skryté údaje se nepřevezmou.
- **Doménová validace.** Pravidla závislá na více položkách výsledku vytvoří konflikt `Reference`:
  - vazba revize, kterou výsledné pole nepřijme, například převzaté povinné pole proti místní nepovinné vazbě;
  - předchůdce, který není archivovaný;
  - převzatá politika, která neplatí pro svou výslednou revizi, například Omit na klíči.

  Konflikt nese importovaná položka. Pokud převzatá položka poruší místní, nese ho převzatá položka. Kandidát bez konfliktů musí projít celou validací přenosného modelu a odpovídat výslednému grafu analýzy. Jinak sloučení skončí chybou, nikdy tichou opravou. Překročení celkových limitů schématu (2 048 polí, 256 skupin) končí kódem `XmlRestoreMergeInvalidCandidate`.
- **Změny společné infrastruktury D3.2.1.** Při implementaci se ukázaly mezery, kvůli kterým by sloučení nebylo idempotentní nebo by vytvořilo neplatného kandidáta. Všechny opravy jsou v analýze a pokrývají je testy D3.3, z toho dvě ověřila záměrná dočasná regrese.
  1. **Sloty referencí.** Obsah uzlu nesl surová ID referencí: pole a kategorie vazeb, záznamové klíče, revize a pole politiky, skupinu, kategorii a předchůdce pole a zdroje feedu. Revize přemapovaná na kopii pole se proto při druhém importu jevila jako změněná. Obsah nyní reference nenese a uzel má uspořádané sloty, které se porovnávají po přemapování. Význam pole porovnává kategorii a předchůdce jen jako přemapované hrany. Přesměrování pole proto porovnává výslednou kategorii.
  2. **Kopie vlastníka.** Dřívější kopii feedu analýza rozpozná bez seznamu zdrojů, protože zdroje se rozhodují až po feedu. Že výsledné zdroje feed uvádí, hlídá kontrola kontextu.
  3. **Vyřazení podle názvu.** `KeepLocal` u kolize názvu vyřadí novou položku až po rozhodnutích. Rozhodnutí se proto opakují, dokud tato vyřazení nejsou stabilní. Potvrzené přesměrování na položku vyřazenou podle názvu pak platí i při porovnání opakovaného importu.
  4. **GUID polí a lokálních vazeb.** Sémantické pole a lokální vazba sdílejí GUID vazeb. Jejich střet je konflikt identity a kopie toto GUID nesmí použít.
  5. **Dvojí přesměrování.** Odkaz držený vazbou i záznamovým klíčem se přesměruje jednou. Dřív vyvolal výjimku v konstruktoru mapy.
  6. **Kontrakty.**
     - `XmlRestoreAnalysis` nese rozhodnutí (`Resolutions`, `Decision`) pro konflikty projekcí.
     - `IXmlCatalogMerge` přijímá chybějící příchozí katalog.
     - `XmlCatalogProjection` má volitelného kandidáta, `SourceOrders` a `Requirements`. Totéž platí pro D3.4.
     - `XmlBackupValidation.CheckPolicy` je interní pro kontrolu politiky, bez změny chování.
- **Hranice a otevřené body.**
  - D3.3 nečte databázi ani soubory a není zapojená do produkce.
  - Obsah uzlů workspace dál nese surové reference. Idempotenci workspace s přemapovanými odkazy, například předvolba odkazující na zkopírovaný feed, musí vyřešit D3.5 stejným mechanismem slotů.
  - D3.6 zobrazí `SourceOrders` a `Requirements` v náhledu a předá je D4.

| Blok | Odpovědnost z D3.3 | Akceptační kritérium |
|---|---|---|
| D3.4 Replace | Vrací stejný tvar projekce včetně `SourceOrders` a `Requirements` a stejné doménové validace výsledku. | Kandidát bez konfliktů projde validací a odpovídá výsledku analýzy. |
| D3.5 Workspace | Sloty pro reference preferencí a předvoleb, aby opakovaný import s přemapovanými odkazy nebyl změnou. | Druhý import stejného souboru se stejnými volbami nezmění workspace. |
| D3.6 Plán | Náhled vypíše výsledné pořadí zdrojů a místní podmínky. Rozhodnutí o ponechaných zdrojích se váže do potvrzení. | Změna rozhodnutí o pořadí změní otisk potvrzení. |
| D4 Aplikace | Uplatní `Requirements`: zdroje bez tajných údajů a schválení, zneplatněný důkaz feedu, nepotvrzené revize, ověření místních potvrzení a pozastavené politiky. | Po sloučení se bez místního rozhodnutí nespustí aktualizace, indexace ani retence. |

#### Schválený rozsah SPB-07D.3.4

Uživatel 4. 12. 2026 uzavřel D3.3 na `7921432`. Opravy společné analýzy z D3.3 jsou součástí schváleného základu. D3.4 implementuje plánovací projekci nahrazení katalogu XML Feed Exploreru nad kontraktem `IXmlCatalogReplace`, společným analyzátorem a mapou identit. Rozsah tvoří `XmlRestoreReplace.cs` a `XmlRestoreReplaceTests.cs`.

- **Nahrazení konfigurace.**
  - Výsledný katalog odpovídá příchozí konfiguraci a potvrzeným rozhodnutím.
  - Chybějící část zálohy zachová místní katalog beze změny. Přítomná prázdná část je požadavek na vyprázdnění.
  - Zachovají se identity, rodičovské vazby, význam autorských revizí, pořadí zdrojů a úplnost přenosu.
  - Ponechané místní objekty si zachovají vlastní reference. Neměnné revize se nikdy automaticky nepřepisují.
- **Historické závislosti.**
  - `IXmlHistoryDependencies` se rozpracuje nad konzistentním read-only snímkem skutečného katalogu v14.
  - Prověří se generace a indexy, snapshoty a akvizice, historické mapovací revize, strukturální pozorování, provozní záznamy a žurnály, místní potvrzení a další důkazy.
  - Odstranění identity s místní historií se zablokuje. Závislosti se neodstraňují jen proto, aby šla obnova provést.
  - U odstranění objektů bez závislostí musí být rozsah odstranění výslovně uvedený v náhledu.
- **Invalidace generací.** Plánovací reprezentace invalidace aktuálních generací při změně zdroje, mapování, záznamových klíčů nebo indexovací definice.
  - Historická generace zůstane zachovaná.
  - Invalidovaná generace se nepoužije jako aktuální index nové konfigurace a retence ji automaticky neodstraní.
  - Ochrana zahrnuje sdílená indexová těla a potřebné snapshoty.
  - Ochrana bude později viditelná a uživatelsky uvolnitelná.
  - D3.4 jen plánuje. Skutečná invalidace a trvalé uložení ochrany patří do D4.
- **Místní stav.**
  - Použije se společný výstup `XmlCatalogProjection`, `SourceOrders` a `XmlLocalRequirement` z D3.3.
  - Nové nebo změněné zdroje nemají přenesená místní oprávnění.
  - Důkazy zůstávají jen při prokazatelné shodě.
  - Nové revize nemají místní potvrzení.
  - Politiky jsou pozastavené do místní aktivace.
  - Obnova sama nespustí aktualizace, indexaci, fallback ani retenci.
  - Rozšíření společného kontraktu o ochranu historických generací musí být použitelné i pro Merge.
- **Ověření.**
  - Cílené testy pokryjí:
    - nahrazení existujícího katalogu;
    - `absent` proti přítomné prázdné konfiguraci;
    - odstranění položek bez historie a zablokování odstranění položek s historií;
    - zachování historického významu sémantických polí a revizí;
    - přemapování referencí;
    - návrh invalidace generací a ochranu jejich závislostí;
    - podmínky místní aktivace;
    - idempotenci a determinismus;
    - úplnou doménovou validaci výsledku.
  - Ověří se i regrese společné sady D3.2–D3.3.
- **Hranice.**
  - D3.4 zůstává jen pro čtení: žádné migrace, zápisy do SQLite, fyzické mazání, aktualizace zdrojů ani změny skutečných generací.
  - D3.5 a D3.6 se zatím nezahajují.
  - Uživatel souhlasí se samostatným commitem SPB-07D.3.4 a jeho pushem do `feature/settings-profiles-backup`.
  - `main`, verze komponent a `artifacts/current/` se nemění. Produkční obnova a automatické zálohy zůstávají neaktivní.

#### Implementace SPB-07D.3.4

[Nahrazení](../src/Modules/XmlFeedExplorer/XmlRestoreReplace.cs) · [Společná stavba kandidáta](../src/Modules/XmlFeedExplorer/XmlRestoreCatalog.cs) · [Historie a invalidace](../src/Modules/XmlFeedExplorer/XmlRestoreHistory.cs) · [Čtení historie v14](../src/RadimHub.XmlFeeds/CatalogBackupRead.cs) · [Kontrakty](../src/Modules/XmlFeedExplorer/XmlRestoreContracts.cs) · [Testy](../tests/RadimHub.Tests/XmlRestoreReplaceTests.cs)

- **Nahrazení.** `XmlRestoreReplace` sestaví kandidáta z příchozí části, z místních položek, které výsledek ponechává, a z analýzy D3.2. Nic neotevírá ani nezapisuje.
  - Vstupní podmínky odpovídají sloučení. Jiný vstup odmítne s kódy `XmlRestoreReplaceMode`, `XmlRestoreReplaceBlocked` a `XmlRestoreReplaceMismatch`.
  - Výsledek má pořadí příchozího katalogu. Nové, kopírované a převzaté položky pocházejí z příchozí části a mají reference podle mapy identit. Nastavení vazeb zůstává autorské stejně jako v D3.3.
  - Shodné položky, dřívější kopie a položky ponechané volbou `KeepLocal` jsou místní objekty s vlastními referencemi. Shoda jen v přenosné projekci ponechává místní stav.
  - Autorskou revizi nelze převzít pod stejným ID. Sémantické pole lze převzít jen se stejným významem. Obojí zajišťuje analýza D3.2.
  - Feed uvádí přesně ty zdroje, které jsou ve výsledku, v potvrzeném pořadí. `SourceOrders` ukazuje každé změněné pořadí, `Retained` je u nahrazení prázdný.
  - Část `absent` vrátí místní katalog beze změny, i když má historii.
  - Přítomná prázdná část odstraní všechny místní položky. Pokud místní katalog chybí, vznikne z prázdné části prázdný platný katalog.
- **Odstranění a historie.**
  - Každá odstraněná místní položka je změna `Removed` a záznam v `Removals` s místními daty, která na ní závisí. Náhled tak uvádí přesný rozsah odstranění.
  - Odstranění blokuje historie: generace, akvizice, snapshot a poslední úspěch, strukturální pozorování, provozní záznamy a místní potvrzení.
  - Blokované odstranění je konflikt `Reference` položky bez souvisejícího ID. Popis uvádí souhrnné počty podle druhu. Žádná volba odstranění nepovolí a závislosti se nemažou. Bezpečnou cestou je sloučení.
  - Validátor zdroje a jeho místní oprávnění nejsou historie. Náhled je uvede v rozsahu odstranění a odstraní se spolu se zdrojem. Úklid obálek trezoru se podle D1 odkládá.
  - Volba `CopyIncoming` u položky s historií zablokuje odstranění originálu. Pokud má originál zůstat, je správnou volbou `KeepLocal`.
- **Čtení historie v14.**
  - `FeedCatalog.ReadBackupSnapshot(..., history: true)` čte historii ve stejné odložené read-only transakci jako konfiguraci exportu. Platí stejné kontroly verze, integrity, FK a časového limitu.
  - `XmlFeedExplorerBackup.CaptureForRestore` vrací přenosný payload a `XmlHistoryDependencies` z jednoho snímku. Chybějící katalog nemá historii. Zapojení do komponentového plánu patří D3.6.
  - Počty se agregují nad klíči. Žádná indexovaná hodnota se nečte.
  - Historie polí, lokálních vazeb a kategorií se odvozuje z generací revizí, které je vážou. Odpovídá to odkazům v `IndexedValues` a `IndexOmittedValues`.
  - Skupiny feedů, skupiny schématu, profily a politiky vlastní historii nemají. Historie profilu je historie jeho revizí.

  | Prověřená oblast | Tabulky a údaje v14 | Položka | Druh závislosti |
  |---|---|---|---|
  | Generace a indexy | `FeedGenerations` ve všech stavech (FK bez kaskády); přes revizi i `IndexedValues` a `IndexOmittedValues` | feed, revize, pole, lokální vazba, kategorie | `Generation` |
  | Snapshoty a akvizice | `FeedAcquisitions`, `Feeds.snapshot` a `Feeds.success` | feed | `Acquisition`, `Snapshot` |
  | Historické mapovací revize | `FeedGenerations.revision`, potvrzení a důkaz v `MappingRevisions` | revize | `Generation`, `Confirmation` |
  | Strukturální pozorování | `StructureHistory`, `StructureMonitorEvents`; `ObservationRevisions`, `StructureComparisons` | feed; revize | `Observation` |
  | Provozní záznamy a žurnály | `UpdateAttempts`. `WorkFiles` nese jen fázi a hash snapshotu, bez položky katalogu | feed | `Operation` |
  | Místní důkazy zdroje | `Validators`, tajný odkaz, síťová důvěra, veřejné HTTP a přesměrování v konfiguraci zdroje | zdroj | `Validator`, `Permission` (neblokují) |
- **Invalidace generací.** Sloučení i nahrazení plní `Protections` společným `XmlGenerationPlanner`.
  - Aktuální generace je ve stavu `Building`, `Ready` nebo `Active`.
  - Důvody invalidace:
    - `Source`: zdroje feedu, jejich pořadí nebo fallback;
    - `Mapping`: revize indexu nebo definice pole, které váže revize indexu či revize, se kterou generace vznikla;
    - `RecordKeys`: klíče politiky nebo revize;
    - `IndexDefinition`: režim, cesta, pole, trigram a rozpočty.
  - Počítá se jen změna způsobená obnovou. Prezentace, interval, povolení, spouštěče, automatika ani retence generaci nezneplatní. Spadají pod `PolicyActivation`. Odstraněná explicitní politika se porovná s doménovou výchozí politikou `Structural`.
  - Záznam ochrany nese generaci, její revizi, akvizici, generace se sdílenými těly z `GenerationOrigins` a potřebné snapshoty. Potřebný je vlastní snapshot generace a snapshot posledního úspěchu feedu, protože D4 tento úspěch přestane uznávat jako důkaz.
  - D4 z generace udělá historickou generaci pod původními ID. Nepoužije ji jako aktuální index ani pro přírůstkové znovupoužití.
  - Retence generaci, těla ani snapshoty neodstraní. Ochrana se uloží s operací, bude viditelná v modulu a uvolní ji jen uživatel.
  - Odstraněný feed ochranu nedostane, protože odstranění jeho historie je blokované.
- **Místní stav.** Platí pravidla D3.3 pro `Requirements`. Navíc odstraněná explicitní politika vyžaduje `PolicyActivation` a odstraněný zdroj mění akviziční konfiguraci feedu (`FeedEvidence`).
- **Změny společné infrastruktury.**
  1. **Kontrakty.**
     - `XmlCatalogProjection` má `Removals` a `Protections`.
     - `IXmlHistoryDependencies` místo `IsReferenced` vrací typované závislosti s počty, aktuální generace a snapshot posledního úspěchu.
     - `IXmlCatalogMerge.Merge` přijímá historii, aby i sloučení plánovalo ochranu generací, jak požaduje zadání. Sloučení nic neodstraňuje.
  2. **Společná stavba kandidáta.** Stavba kandidáta se přesunula ze `XmlRestoreMerge.cs` do společné `XmlCatalogRun` v `XmlRestoreCatalog.cs`.
     - Chování sloučení se nemění. Devět testů D3.3 prošlo se stejnými tvrzeními, jen s novým parametrem.
     - Text konfliktu limitu zdrojů zní „Výsledný feed…“.
  3. **Dřívější kopie v analýze.** Potvrzená kopie zůstává výsledkem opakovaného importu i po odstranění místního originálu.
     - Bez této úpravy by opakované nahrazení s volbou `CopyIncoming` importovalo položku pod původním ID a dřívější kopii odstranilo. Sloučení po ručním smazání originálu by vytvořilo duplicitu.
     - Přijme se jen ekvivalentní dřívější kopie. Jinak je položka nová.
  4. **Čtení pro obnovu.** `XmlFeedExplorerBackup.Capture` je rozdělený na export a čtení pro obnovu. Export se nemění.

| Blok | Odpovědnost z D3.4 | Akceptační kritérium |
|---|---|---|
| D3.5 Workspace | Odkazy předvoleb na položky odstraněné nahrazením resetuje podle `OptionalReferences`. | Žádný reset není tichý. |
| D3.6 Plán | Získá snímek přes `CaptureForRestore` a předá stejnou historii sloučení i nahrazení. Náhled zobrazí `Removals` a `Protections` a potvrzení je váže. | Změna rozsahu odstranění nebo ochrany změní otisk potvrzení. |
| D4 Aplikace | Pod bránou znovu ověří závislosti a odstraní jen položky bez historie. Uplatní `Protections` jako trvalou, viditelnou a uživatelsky uvolnitelnou ochranu historických generací, jejich těl a snapshotů. | Po nahrazení zůstanou generace, těla a snapshoty zachované i po běhu retence, dokud je uživatel neuvolní. Invalidovaná generace se nepoužije jako aktuální index. |

#### Schválený rozsah SPB-07D.3.5

Uživatel 4. 12. 2026 uzavřel D3.4 na `56e1879` a schválil přesun společné stavby kandidáta do `XmlRestoreCatalog.cs`. D3.5 implementuje plánovací projekci workspace XML Feed Exploreru nad připraveným kontraktem `IXmlWorkspaceProjection`. Rozsah tvoří `XmlRestoreWorkspace.cs` a `XmlRestoreWorkspaceTests.cs`.

- **Workspace.** Projekce pracuje nad výsledným katalogem sloučení i nahrazení a používá společnou mapu identit. Zahrnuje:
  - vybranou sekci a skupinu;
  - pracovní feed a výběr feedu v knihovně;
  - vyhledávání a jeho rozsah;
  - porovnávání a analytické předvolby;
  - kontrolu kvality a její pravidla;
  - strukturální monitoring;
  - historii a časovou osu;
  - obohacovací předvolby;
  - exportní a obrazové profily;
  - rozložení panelů a tabulek a ostatní přenosné preference.
- **Reference a idempotence.** Workspace se sjednotí s mechanismem `Slots` z D3.3.
  - Reference se oddělí od vlastního obsahu předvoleb a porovnávají se až po přemapování.
  - Zachová se pořadí a význam jednotlivých referencí.
  - Rozliší se globální sémantická pole a lokální vazby.
  - Ponechané místní předvolby se nepřemapovávají podle příchozí mapy.
  - Opakovaný import se stejnými rozhodnutími nevytváří další kopie ani konflikty.
- **Sloučení a nahrazení.**
  - Sloučení zachová místní předvolby a podle potvrzených rozhodnutí přidá nebo převezme příchozí.
  - Nahrazení respektuje příchozí konfiguraci a položky ponechané uživatelem.
  - Chybějící workspace nesmí vymazat místní nastavení ani vytvořit nové úložiště. Pokud změna katalogu zneplatní jeho reference, postupuje se podle potvrzeného řešení konfliktu nebo resetu.
  - Zachová se rozdíl mezi `absent`, `null` a prázdnou kolekcí.
- **Neplatné reference a resety.**
  - Povinná reference bez platného cíle je konflikt.
  - Volitelnou referenci lze nahradit neutrální hodnotou podle jejího skutečného významu.
  - Každý reset je v náhledu vykázaný samostatně a je součástí potvrzení.
  - Prázdný ručně vybraný rozsah se nikdy automaticky nezmění na `All`.
  - Pracovní feed se odvozuje z výsledného katalogu, ne ze zastaralého názvu.
- **Přemapování cest.** Použije se stávající `PathRemapper`.
  - Přemapují se výhradně skutečně typované souborové, adresářové a výstupní cesty. URL, XML selektory, jmenné prostory ani libovolné texty se nepřemapovávají.
  - Kontrolují se zakázané cíle, traversal, zařízení a kolize cest.
  - Dostupnost vzdálených umístění se neověřuje a zdroje se nekontaktují.
  - Zachová se požadavek na místní potvrzení síťových oprávnění včetně `AllowPublicHttp` u obrazových profilů.
- **Ověření.**
  - Cílené testy pokryjí:
    - workspace v režimu sloučení i nahrazení;
    - chybějící a přítomnou prázdnou konfiguraci;
    - přemapování feedů, skupin, sémantických polí a lokálních vazeb;
    - přemapování všech typů předvoleb;
    - kolize ID a názvů profilů;
    - opakovaný import přemapovaných předvoleb;
    - zachování místních referencí;
    - povinné reference a potvrzované resety;
    - zachování ručního rozsahu hledání;
    - přemapování povolených cest a odmítnutí zakázaných;
    - výslednou doménovou validaci proti katalogu.
  - Při zásahu do společného analyzátoru se ověří regrese společné sady D3.2–D3.4.
- **Hranice.**
  - D3.5 zůstává čistě plánovací a jen pro čtení.
  - Sestavení společného komponentového plánu, potvrzovací otisk všech projekcí, `Removals`, `Protections`, `SourceOrders` a `Requirements` patří D3.6. Výkon čtení historie zůstává v kvalifikačním plánu. Skutečná invalidace, transakční ochrana generací a rollback patří D4.
  - Uživatel souhlasí se samostatným commitem SPB-07D.3.5 a jeho pushem do `feature/settings-profiles-backup`. D3.6 se zahájí po společném review.
  - `main`, verze komponent a `artifacts/current/` se nemění. Produkční obnova a automatické zálohy zůstávají neaktivní.

#### Implementace SPB-07D.3.5

[Projekce workspace](../src/Modules/XmlFeedExplorer/XmlRestoreWorkspace.cs) · [Přemapování cest](../src/Modules/XmlFeedExplorer/XmlRestorePaths.cs) · [Graf](../src/Modules/XmlFeedExplorer/XmlRestoreGraph.cs) · [Analýza](../src/Modules/XmlFeedExplorer/XmlIdentityMap.cs) · [Kontrakty](../src/Modules/XmlFeedExplorer/XmlRestoreContracts.cs) · [Testy](../tests/RadimHub.Tests/XmlRestoreWorkspaceTests.cs)

- **Reference ve `Slots`.** Graf i projekce procházejí reference workspace jedním společným průchodem `XmlWorkspaceSlots` v pevném pořadí obsahu.
  - Graf zapíše každou referenci do `Slots` a do obsahu dá prázdné GUID. Porovnání proto stejně jako u katalogu probíhá až po přemapování a zachovává pořadí i význam referencí.
  - Pole vyhledávání mimo sémantické schéma je lokální vazba jediného profilu, který ho v uloženém rozsahu vlastní. Ostatní pole jsou globální sémantická pole.
  - Číslo schématu workspace je formát úložiště, ne obsah. Výsledek má schéma 2, jakmile obsahuje rozložení nebo knihovnu.

  | Reference | Povinná | Neutrální hodnota |
  |---|---|---|
  | Skupina, pole vyhledávání, feed knihovny, pracovní feed, referenční feed a cenový kontext porovnání, kvality a historie | ne | `null` |
  | Rozsahy feedů a skupin, sloupce vyhledávání, identita a pole porovnání, kvality a historie, feedy časové osy | ne | odebrání prvku. Pořadí ostatních zůstane a ruční rozsah nikdy nepřejde na `All`. |
  | Feed historického porovnání sortimentu a dvojice hodnot | ne | celá předvolba `null`, protože bez feedu nemá význam |
  | Pole pravidel kvality, protože jejich počet určuje druh pravidla | ano | konflikt |
  | Všechny reference obohacovacích předvoleb a polí exportních profilů | ano | konflikt |

- **Projekce.** `XmlRestoreWorkspace` pracuje nad výsledným katalogem sloučení i nahrazení a jen čte.
  - Importované položky, tedy nové, kopírované a převzaté, dostanou identitu a název z mapy identit. Jejich reference se přemapují mapou. Potvrzený retarget přesměruje povinnou referenci, kterou řeší. Volitelná reference na stejný chybějící cíl se resetuje, jak ji uvádí mapa.
  - Místní položky ve výsledku jsou místní objekty s vlastními referencemi. Jde o shodné položky, dřívější kopie a přejmenování a položky ponechané uživatelem. Příchozí mapa je nikdy nepřemapuje. Uplatní se u nich jen resety.
  - Sloučení zachová místní knihovny v jejich pořadí a nové a kopírované položky přidá za ně. Převzatá položka zůstane na místní pozici. Nahrazení sleduje příchozí pořadí a ponechané místní objekty.
  - Chybějící příchozí workspace vrátí místní workspace jen s resety, které vyžaduje výsledek katalogu. Chybějící místní workspace zůstane chybějící. Knihovna `null` zůstane `null` jen tam, kde ji tak mají obě rozhodující strany. Přítomná prázdná knihovna zůstane prázdná.
  - Každý reset je samostatný záznam `XmlPreferenceReset`. Obsahuje položku, cestu předvolby, cíl a neutrální hodnotu. Hrany resetů váže kanonická mapa identit a celý seznam převezme otisk D3.6.
  - Pokud by kopie udělaly lokální pole vyhledávání nejednoznačným, resetuje se stejně jako reference bez cíle.
  - Překročení limitu knihovny (64, 64 a 32 položek) je konflikt knihovny bez volby.
  - Importovaný obrazový profil nikdy nenese místní schválení veřejného HTTP. Kandidát ponechá `RequiresPublicHttpApproval` a profil uvede v `PublicHttpApprovals`. Shodný místní profil si schválení ponechá.
  - Pracovní feed se ve výsledku nese jen jako ID. `XmlRestoreWorkspace.WorkingFeed` odvozuje název z výsledného katalogu, nikdy z uloženého názvu.
  - Projekce běží jen pro analýzu bez konfliktů a pro stejné části, ze kterých analýza vznikla. Jinak skončí kódy `XmlRestoreWorkspaceBlocked` a `XmlRestoreWorkspaceMismatch`. Kandidát bez konfliktů musí projít doménovou validací proti výslednému katalogu a odpovídat položkám analýzy. Selhání je chyba `XmlRestoreWorkspaceInvalidCandidate`, nikdy tichá oprava.
- **Přemapování cest.** Workspace typované cesty nemá. Exportní profily neukládají výstup a šablony názvů obrázků jsou relativní, bez oddělovačů. Typované cesty XML jsou absolutní umístění souborových a adresářových zdrojů katalogu.
  - `XmlRestorePaths.Remap` je přemapuje v příchozím payloadu před analýzou, takže se položky porovnávají až po přemapování.
  - URL, položky archivu, masky, selektory, jmenné prostory ani jiný text se nemění.
  - Potvrzená individuální cesta (`RemapItemPath` na konfliktu cesty zdroje) má přednost před pravidly a znovu se kontroluje.
  - `WindowsAbsolutePath` nepustí traversal, zařízení, ADS ani relativní cestu. Cíl uvnitř chráněného místního úložiště RadimHubu, příliš dlouhá cesta a přemapování, po kterém by jeden feed četl tentýž soubor dvěma zdroji, jsou konflikty cesty. Do kolize se počítají i místní zdroje, které sloučení ponechá.
  - Nic se neotevírá ani nekontaktuje.
  - Přemapovaný zdroj je změněný zdroj. Nedostane místní oprávnění a čeká na místní doplnění podle D3.3.
- **Změny sdílené infrastruktury.**
  1. **Graf.** Workspace má `Slots` a neutrální obsah místo surových referencí. Hrany a jejich povinnost zůstávají.
  2. **Analýza.**
     - Nastavení workspace je jediná položka, kterou lze ponechat nebo převzít, ale nelze ji kopírovat.
     - Potvrzené přejmenování (`RenameIncoming`) zůstává výsledkem opakovaného importu. Místní položka pod stejnou identitou s potvrzeným názvem, klíčem nebo plánem přiděleným číslem revize je shodná. Bez této úpravy by opakovaný import přejmenované předvolby i katalogové položky vyvolal konflikt identity.
  3. **Kontrakty.**
     - `XmlWorkspaceProjection` má kandidáta s povoleným `null`, `Resets` a `PublicHttpApprovals`.
     - `IXmlWorkspaceProjection` už nepřijímá `PathRemapper`, protože cesty přemapovává `XmlRestorePaths` nad katalogem.

| Blok | Odpovědnost z D3.5 | Akceptační kritérium |
|---|---|---|
| D3.6 Plán | Před analýzou zavolá `XmlRestorePaths.Remap` s chráněnými kořeny z `HubPaths` a stejnými rozhodnutími. Projekci workspace předá kandidáta katalogu. Náhled ukáže změny cest, konflikty cest, resety a požadavky na schválení veřejného HTTP. Otisk je váže. | Změna pravidla cesty, resetu nebo schválení změní otisk potvrzení. |
| D4 Aplikace | Zapíše workspace jen tam, kde kandidát existuje. Pracovní feed doplní názvem z výsledného katalogu. Importované obrazové profily uloží bez povoleného veřejného HTTP do místního schválení. | Chybějící workspace se nevytvoří a veřejné HTTP se bez místního potvrzení nepovolí. |

#### Schválený rozsah SPB-07D.3.6

Uživatel 4. 12. 2026 uzavřel D3.5 na `3b23721` a schválil přesun přemapování typovaných cest před analýzu katalogu. D3.6 propojí existující implementace do společného komponentového plánovače `IComponentRestorePlanner` z D3.1. Použije `CaptureForRestore`, `XmlRestorePaths`, `XmlRestoreAnalyzer`, `XmlRestoreMerge`, `XmlRestoreReplace`, `XmlRestoreWorkspace` a `XmlGenerationPlanner`. Paralelní implementace doménové logiky nevznikne.

- **Konzistentní výchozí stav.**
  - Katalog, historie a workspace pocházejí z jednoho konzistentního read-only snímku.
  - Obě původní revize jsou svázané s plánem. Změna kteréhokoliv úložiště zneplatní potvrzení, i když jde o nezměněnou závislost.
  - Revize zohledňují i místní stav, který ovlivňuje bezpečnost plánované obnovy.
  - Chybějící úložiště se nevytváří a nic se nemigruje.
- **Přemapování cest.** `XmlRestorePaths` dostane úplný seznam chráněných kořenů RadimHubu. Prověří se:
  - cesty uvnitř chráněného úložiště;
  - nadřazené adresáře, jejichž způsob prohledávání může zasáhnout chráněné úložiště;
  - kolize cest nad skutečným výsledným katalogem, nejen nad příchozím payloadem;
  - individuální přemapování a jeho přednost před obecnými pravidly;
  - zachování nepřenosných místních oprávnění mimo kandidáta.

  Kontrola zůstává lexikální a read-only. Soubory zdrojů se neotevírají a síť se nekontaktuje.
- **Potvrzovaný plán.** Potvrzovací otisk zahrnuje:
  - obě původní revize a oba výsledné kandidáty;
  - režim obnovy a všechna rozhodnutí uživatele;
  - kanonickou mapu identit;
  - `SourceOrders`, `Requirements`, `Removals` a `Protections`;
  - resety včetně dodatečných resetů z projekce workspace;
  - `PublicHttpApprovals` a přemapování cest.

  Žádná bezpečnostně významná část nesmí zůstat jen pomocnou informací náhledu.
- **Finální validace.**
  - Úplná validace výsledného katalogu a workspace jako jednoho celku a kontrola referenčního uzávěru.
  - Ověření efektivních záznamových klíčů, indexovacích politik a `Overflow`.
  - Kontrola neměnnosti autorských revizí a ochrany historie.
  - Deterministické pořadí výsledků a konfliktů.
  - Uživatelsky srozumitelné odmítnutí překročených limitů.
  - Plán s nevyřešenými konflikty nelze potvrdit. Žádné tiché resety, odstranění ani aktivace.
- **Integrační ověření.** Celý průchod od přenosné zálohovací obálky po potvrzený komponentový plán:
  - Merge a Replace;
  - existující a chybějící úložiště;
  - reálný katalog v14 a workspace 1 a 2;
  - opakovaný import a determinismus;
  - přemapování celého referenčního grafu;
  - konflikty a jejich řešení;
  - historické závislosti a plán ochrany generací;
  - změny každého úložiště po vytvoření plánu a změny relevantního místního stavu;
  - vazba všech bezpečnostních podmínek na potvrzovací otisk.

  Provede se Release build a relevantní regresní sady exportu, XML obnovy a společného `RestorePlanner`.
- **Hranice.**
  - D3.6 dokončuje výhradně plánovací vrstvu. Transakční zápisy, migrace katalogu, chráněné kopie, invalidace generací a rollback patří do D4.
  - Produkční registrace a aktivace obnovy ani automatických záloh se neprovádí.
  - Uživatel souhlasí se samostatným commitem SPB-07D.3.6 a jeho pushem do `feature/settings-profiles-backup`. D4 se zahájí po společném závěrečném review celé D3.
  - `main`, verze komponent a `artifacts/current/` se nemění. Testovací výstupy zatím zůstávají.

#### Implementace SPB-07D.3.6

[Komponentový plán](../src/Modules/XmlFeedExplorer/XmlRestorePlan.cs) · [Přemapování a kontrola cest](../src/Modules/XmlFeedExplorer/XmlRestorePaths.cs) · [Čtení pro obnovu](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs) · [Chráněné kořeny](../src/RadimHub.Shell/HubComponents.cs) · [Testy](../tests/RadimHub.Tests/XmlRestorePlanTests.cs)

- **Komponentový plánovač.** `XmlRestorePlanner` implementuje `IComponentRestorePlanner` a skládá existující bloky v tomto pořadí:
  1. `CaptureForRestore` přečte místní payload, historii a obě revize z jednoho read-only snímku;
  2. `XmlRestorePaths.Remap` přemapuje typované cesty příchozí části s chráněnými kořeny;
  3. `XmlRestoreAnalyzer` rozhodne identity;
  4. `XmlRestoreMerge` nebo `XmlRestoreReplace` sestaví katalog se stejnou historií a `XmlGenerationPlanner` naplánuje ochranu generací;
  5. `XmlRestoreWorkspace` promítne workspace nad výsledným katalogem;
  6. `XmlRestorePaths.Check` posoudí cesty výsledného katalogu a `XmlRestoreFinal` ověří výsledek jako celek.

  Doménová logika zůstává v blocích D3.2–D3.5. Projekce se spustí jen tam, kde to dovolí předchozí rozhodnutí: katalog bez konfliktů analýzy katalogu, workspace bez konfliktů analýzy a katalogu. Jinak náhled ukáže konflikty a projekce se dopočítá po jejich vyřešení.
- **Cíle.** `XmlRestoreTarget` pro `xmlfeedexplorer.catalog` a `xmlfeedexplorer.workspace` čte revizi stejným snímkem. Všechny zapisující kroky (`Preflight`, kopie, `Apply`, návrat) odmítají s `XmlRestoreApplicationPending`, protože patří do D4. `XmlFeedExplorerRestore.Create` sestaví plánovač a oba cíle, produkčně se neregistrují.
- **Revize.**
  - Revize katalogu je SHA-256 celé konfigurace přečtené ze SQLite včetně místního stavu, který přenosný payload vynechává. Patří sem úplná konfigurace zdrojů (tajný odkaz, síťová důvěra, schválení veřejného HTTP a přesměrování), místní potvrzení a důkaz revizí a historie, kterou plán posuzuje: počty podle položek, aktuální generace se sdílenými těly a snapshoty posledních úspěchů. Razítko nese verzi schématu (`xml-catalog-v14:`).
  - Revize workspace je SHA-256 přesných uložených bajtů (`xml-workspace:`), přečtených přes handle, který brání zápisu.
  - Chybějící úložiště má `RestoreRevision.Missing`. Nic se nezakládá ani nemigruje.
  - `RestorePlanner` ověří revize obou cílů před výpočtem a po něm. Koordinátor je kontroluje znovu pod bránou, takže změna kteréhokoliv úložiště zneplatní potvrzení, i když jde o nezměněnou závislost.
- **Chráněné kořeny.** `HubComponents.ProtectedRoots` vrací kořen RadimHubu (Shell, všechny moduly, body návratu) a úložiště Rozcestníku, které leží mimo kořen (`RozcestnikTransfer.StorageDirectory`). Plánovač k nim vždy přidá vlastní adresář modulu.
- **Kontrola cest.** Je lexikální a read-only. `XmlRestorePaths.Protection` sdílí `Remap` i kontrola výsledku a odmítne:
  - cestu uvnitř chráněného kořene;
  - UNC cestu k tomuto počítači (smyčka nebo název počítače). Administrativní sdílení disku (`C$`) se posoudí jako odpovídající místní cesta, jiné sdílení lexikálně ověřit nejde, proto se odmítne;
  - složku, jejíž maska by mohla zahrnout chráněný kořen. Zdroj složky čte jen soubory přímo ve složce (`TopDirectoryOnly`). Chráněné úložiště proto zasáhne jen bezprostředně nadřazená složka, jejíž maska odpovídá názvu kořene. Maska s `~` se kvůli krátkým názvům 8.3 bere jako shodná. Vzdálenější předci úložiště zasáhnout nemohou.

  `XmlRestorePaths.Check` posuzuje skutečný výsledný katalog. Každý přidaný nebo změněný zdroj musí zůstat mimo chráněné kořeny a v žádném feedu nesmí dva zdroje číst stejný soubor, pokud je aspoň jeden z nich přidaný nebo změněný. Tak se zachytí i kolize nového příchozího zdroje s místním zdrojem, který sloučení ponechá, kterou `Remap` nevidí. Nezměněnou místní konfiguraci kontrola znovu neposuzuje. Individuální cesta (`RemapItemPath`) má přednost před pravidly a kontroluje se znovu. Kandidát nenese žádná místní oprávnění. Přemapovaný zdroj je změněný a čeká na `SourceCompletion`, oprávnění si ponechá jen nezměněný zdroj.
- **Kandidát a potvrzení.** Kandidát každého cíle je kanonický UTF-8 JSON (`radimhub.xmlfeedexplorer.restore-plan`, verze 1) se seřazenými členy objektů, zachovaným pořadím polí a rozlišením chybějící části, `null` a prázdné kolekce.
  - Kandidát katalogu nese výsledný přenosný katalog nebo `absent`, `sourceOrders`, `requirements`, `removals` se závislostmi, `protections` a změny cest `paths`.
  - Kandidát workspace nese výsledný workspace nebo `absent`, pracovní feed pojmenovaný z výsledného katalogu, všechny `resets` včetně dodatečných resetů projekce a `publicHttpApprovals`.
  - Oba nesou režim, příznak `blocked` a informaci, zda projekce proběhla.

  Potvrzovací otisk `RestorePlanner` už váže hash kandidátů, obě původní revize, režim, všechna rozhodnutí, pravidla cest a hash kanonické mapy identit. Bezpečnostní podmínky jsou tedy svázané přes kandidáta a koordinátor je v D4 předá do `Apply` přesně v potvrzené podobě. Sdílený kontrakt obnovy se nemění. `XmlRestorePlanDocument.Read` čte kandidáta pro náhled a aplikaci.
- **Finální validace.** `XmlRestoreFinal.Verify` běží nad plánem bez konfliktů. Porušení invariantu je vada (`XmlRestorePlanInconsistent` nebo `XmlRestorePlanInvalidCandidate`), nikdy tichá oprava ani potvrditelný plán. Ověřuje:
  - že žádná položka mapy není nevyřešená;
  - doménovou validaci katalogu a workspace jako jednoho payloadu (identity, unikátní klíče, efektivní záznamové klíče, politiky s jejich revizí a `Overflow`, odkazy workspace na výsledný katalog) a referenční uzávěr grafu;
  - neměnnost autorských revizí (stejný profil a kanonický obsah);
  - že každá odstraněná položka je v `Removals`, žádná nemá historii a `Protections` odpovídají přepočtu `XmlGenerationPlanner` nad finálním katalogem;
  - že nic nedojde k tiché aktivaci. Přidaný nebo změněný zdroj má `SourceCompletion`, nová revize `RevisionConfirmation`, nová, změněná nebo odstraněná politika a nový feed `PolicyActivation`. Feed se zdrojem čekajícím na doplnění, s `FeedEvidence` nebo s politikou nepotvrzené revize zůstává pozastavený;
  - že žádný reset není tichý. Každý reset mapy identit má záznam projekce a jeho položka je změněná;
  - že každý importovaný obrazový profil, který žádá veřejné HTTP, je v `PublicHttpApprovals`.
- **Limity a pořadí.**
  - Překročení součtů sémantického schématu (2 048 polí, 256 skupin) je nově konflikt s počtem a limitem v textu místo chyby kandidáta.
  - Výsledný katalog nad 32 MiB přenosné zálohy a workspace nad 512 KiB jsou konflikty se srozumitelnou hláškou. Velikost workspace se odhaduje z přenosné podoby, D4 ověří uloženou podobu.
  - Konflikty všech bloků se sloučí po klíči a seřadí podle cíle, druhu, položky a související položky. Plán s konfliktem nelze potvrdit.
- **Změny sdílené infrastruktury.**
  - `CaptureForRestore` vrací `XmlRestoreSnapshot` s oběma revizemi. Workspace se čte do paměti přes stejný handle. Export se nemění.
  - `XmlBackupValidation.Parse` vrací ověřený payload, `Read` ho používá beze změny chování.
  - `XmlRestoreGraph.Node/Sorted` a `XmlIdentityMap.Identity` jsou sdílené kanonické pomocníky. Kódování mapy identit zůstává bajtově stejné.
  - `XmlCatalogRun` má konflikt limitu schématu a `Kinds` pro přepočet ochrany.
  - `XmlRestorePaths` má sdílenou `Protection` a kontrolu výsledku `Check`.
  - Rozcestník má veřejné `StorageDirectory` a Shell `ProtectedRoots`. Jde jen o přidané API.

| Blok | Odpovědnost z D3.6 | Akceptační kritérium |
|---|---|---|
| D4 Aplikace | `Apply` čte potvrzeného kandidáta (`XmlRestorePlanDocument`) a uplatní katalog, `Requirements`, `Removals`, `Protections`, resety a místní schválení HTTP. Pod bránou znovu ověří revize včetně místního stavu, oprávnění zdrojů a cesty proti skutečné identitě cíle. Revizi katalogu doplní o transakční značku. | Změna kterékoliv části kandidáta mění potvrzení. Aplikace nepřidá nic, co kandidát neuvádí, a nevynechá žádnou jeho podmínku. |
| D5 Registrace | Zaregistruje plánovač a oba cíle s `HubComponents.ProtectedRoots`. Náhled zobrazí sekce kandidáta. | Náhled ukazuje pořadí zdrojů, podmínky, odstranění, ochranu, resety, schválení HTTP a změny cest. |

#### Schválený rozsah SPB-07D.4.1

Uživatel 4. 12. 2026 schválil a uzavřel D3.6 i celou plánovací vrstvu D3 na `43998a0`. SPB-07D.4 (transakční aplikace a zotavení) se dělí na sedm samostatně reviewovaných bloků:

1. D4.1 – diagnostika obnovy, audit zapisujících cest a zamykání;
2. D4.2 – migrace katalogu, transakční značka a revize;
3. D4.3 – ochranné kopie a kontrola kapacity;
4. D4.4 – transakční aplikace katalogu a ochrana generací;
5. D4.5 – aplikace workspace a zachování místního stavu;
6. D4.6 – rollback a zotavení po pádu procesu;
7. D4.7 – integrační a bezpečnostní kvalifikace.

Zadání D4.1:

- **Diagnostika nestabilit.** Cílená diagnostika s omezeným počtem opakování pro `WriteFailure` (`UnauthorizedAccessException` z `File.Move` při publikaci žurnálu obnovy) a `SqliteCrash` (`SQLite Error 10: disk I/O error` při čtení syntetického cíle po ukončení procesu). Rozlišit chybu implementace, nesprávné uvolnění prostředků, problém testovací infrastruktury a vnější zásah Windows. Problém se nezakrývá opakováním testu, oslabením kontrol ani obejitím stavu `Blocked`. Prokázaná příčina dostane úzkou opravu s regresním testem, neprokázaná přesný popis okolností a zbývajícího rizika.
- **Audit zapisujících cest.** Navázat na schválenou architekturu D1 a skutečný stav katalogu. Prověřit inicializaci a migraci, `Catalog.Use` a doménová API, plánovač, akvizice a pracovní žurnály, indexovací worker a publikaci generací, údržbu a retenci, piny, potvrzení revizí a strukturální monitoring, workspace s odloženými zápisy a ukončování modulu a procesů. U každé cesty určit zamykání, transakční hranici, účast na společné bráně a odpovědnost za transakční značku.
- **Kontrakt zamykání.** Pořadí globální brány, modulových zámků a SQLite transakcí, ochrana proti deadlockům, koordinace Shellu a worker procesů, bezpečné dokončení nebo zastavení rozpracované práce, blokování nových zápisů během obnovy, ochrana před zastaralým zápisem workspace a oddělení dlouhých výpočtů a síťových operací od krátkých publikačních transakcí. Detailní produkční pozastavení modulu zůstává v D5.
- **Příprava D4.2–D4.7.** Upřesnit rozhraní a akceptační kritéria podle skutečného kódu, zejména transakční revizi katalogu, skutečnou identitu souborových a síťových cest, zachování nepřenosných místních oprávnění, přísnou validaci interních kandidátů, kapacitní limity ochranných kopií, ochranu generací a snapshotů, zotavení při pádu před a po COMMIT a výkonnostní kvalifikaci opakovaného čtení katalogu.
- **Hranice.** Migrace katalogu, skutečná aplikace obnovy ani produkční registrace se v D4.1 neimplementují. Uživatel souhlasí s cílenými opravami, commitem a pushem D4.1 do `feature/settings-profiles-backup`. D4.2 začne po společném review. `main`, verze komponent a `artifacts/current/` se nemění. Produkční obnova a automatické zálohy zůstávají neaktivní. Testovací výstupy D3 zůstávají jako referenční základ.

#### Implementace SPB-07D.4.1

[Přechodné souborové operace](../src/RadimHub.Storage/TransientFileSystem.cs) · [Publikace dokumentu](../src/RadimHub.Storage/DocumentFile.cs) · [Koordinátor](../src/RadimHub.Restore/RestoreCoordinator.cs) · [Testy úložiště](../tests/RadimHub.Kalendar.Tests/StorageTests.cs) · [Testy obnovy](../tests/RadimHub.Restore.Tests/Program.cs)

##### Diagnostika nestabilit

Diagnostika používala dočasný kód, který se do repozitáře nedostal. Šlo o log SQLite přes `sqlite3_config_log`, dotaz Windows Restart Manageru (`RmGetList`) na procesy držící soubor a sondy zkrácení a nahrazení. Kód a patch jsou uložené v `artifacts/spb-07d4/diag/harness/`. Všechna měření jsou z tohoto počítače (Windows 11 Pro 26200, NTFS, Defender vypnutý, aktivní rezidentní ochrana ESET Security, `D:\GIT` mimo index Windows Search).

| Scénář | Zjištění | Příčina a zařazení | Oprava a regrese |
|---|---|---|---|
| `SqliteCrash`, čtení po zabití procesu | Před opravou selhal ve 5 z 20 samostatných běhů. SQLite log ukázal rozšířený kód 1546 (`SQLITE_IOERR_TRUNCATE`) při prvním čtení syntetického katalogu po zabití zapisovatele po COMMIT. Druhý pokus o 20–60 ms později uspěl. Přímá sonda zkrácení `-shm` hned po zabití dostala Win32 1224 (`ERROR_USER_MAPPED_FILE`) ve 20 z 20 zaznamenaných pokusů, přestože podřízený proces už nebyl v seznamu procesů a Restart Manager nehlásil žádného držitele. | **Testovací infrastruktura.** První čtenář WAL databáze po pádu zapisovatele získá výhradní zámek DMS a zkracuje `-shm`. `KillAt` po `Kill()` čekal přes `WaitForExitAsync`. Kontrolní pokusy: podřízený proces s otevřeným mapováním selhal s 1224 ve 14/15 a 15/15 případech při `WaitForExitAsync`, ale v 0/15 a 0/15 při `WaitForExit` na handle procesu. Proces s mapováním zavřeným před zabitím, normálně ukončený proces a zápis v jednom procesu selhaly 0×. `Process.HasExited` v .NET nejprve čte návratový kód, který `TerminateProcess` nastaví hned na začátku ukončování. Asynchronní čekání proto skončí dřív, než Windows uvolní pohledy procesu. Koordinátor se choval správně. | `KillAt` čeká `WaitForExit(10 s)` na signál handle procesu. Nový scénář `TerminationReleasesViews` desetkrát zabije podřízený proces s otevřeným mapováním a hned zkracuje soubor. |
| `SqliteCrash` končící `Blocked` a `WriteFailure` | Při zotavení po pádu selhalo `File.Move` s nahrazením `second.json` (`UnauthorizedAccessException`, 0x80070005) a koordinátor správně skončil `Blocked`. Restart Manager hned po chybě nehlásil žádného držitele a soubor šel výhradně otevřít do 1 ms. Samostatná smyčka 1 500 zápisů `DocumentFile` v jednom procesu bez podřízených procesů selhala stejně v 1–3 případech na 1 500 (asi 0,1 %), u binárních dat i JSON. | **Vnější zásah Windows** odhalující slabé místo publikace. Čerstvě zapsaný soubor na několik milisekund otevře cizí proces nebo filtr souborového systému, nejpravděpodobněji rezidentní ochrana ESET. Nahrazení souboru s otevřeným handle Windows odmítne. Konkrétní proces nelze bez Process Monitoru a administrátorských práv prokázat. Neuvolněný prostředek v našem kódu vyloučila absence držitele i kontrolní smyčky. | `TransientFileSystem.Run` opakuje přejmenování nebo nahrazení nejvýše šestkrát (5–160 ms, celkem nejvýše 315 ms), a to jen při `ERROR_ACCESS_DENIED`, `ERROR_SHARING_VIOLATION` a `ERROR_LOCK_VIOLATION`. Kontrolu revize spustí před každým pokusem. Používá ho publikace `DocumentFile` (žurnál, ukazatel obnovy, dokumenty Shellu a modulů) a přesuny adresářů koordinátoru (`staging` → `pending`, `pending` → `completed`). Tři nové testy úložiště pokrývají krátký cizí handle, trvalý cizí handle se selháním a cizí změnu v době čekání. |

**Ověření oprav.**
- Směs scénářů `SqliteCrash`, `WriteFailure`, `FileCrash`, `TerminationReleasesViews` a `InterruptedRollback` proběhla v Release čtyřikrát:
  - 25 iterací se souběžnými buildy a testovacími sadami: 23 prošlo, 2 selhaly;
  - 15 iterací pod souběžným rebuildem a sadou Kalendáře: 0 selhání;
  - 25 iterací bez zátěže: 0 selhání;
  - 25 iterací pod souběžnými sadami profilů, záloh, integrace a Kalendáře: 0 selhání.
- `FileCrash` a `InterruptedRollback` samostatně: 40 iterací, 0 selhání.
- `SqliteCrash` a `WriteFailure` od opravy neselhaly ani jednou. Před opravou `SqliteCrash` selhával asi ve čtvrtině běhů.
- Mutační kontroly: návrat k `WaitForExitAsync` shodí `TerminationReleasesViews` (`ERROR_USER_MAPPED_FILE`). Publikace bez opakování shodí dva nové testy úložiště. Kontrola revize jen před prvním pokusem shodí test cizí změny. Soubory se poté bajtově obnovily, což potvrdily kontrolní součty.

**Neobjasněný zbytek.** V první dávce skončily jednou `FileCrash` (rodič volá zotavení po zabití procesu, který publikoval `first.json`) a jednou `InterruptedRollback` (závěrečné zotavení po dvojím zabití během rollbacku) stavem `Blocked` místo `RolledBack`. Koordinátor se zachoval bezpečně a nic nepřepsal. Test tehdy příčinu (`RestoreResult.Failure`) nevypisoval. Proto D4.1 doplnila pomocnou kontrolu `Outcome`, která ji přiloží k výjimce. V dalších 105 iteracích, z toho 40 pod podobnou zátěží, se selhání neopakovalo.

Nejpravděpodobnějším vysvětlením je stejný vnější zásah s držením delším než 315 ms při vytížení disku. Prokázané to ale není. Riziko je zařazené do D4.6 a D4.7: přechodná chyba nesmí vést k trvalému `Blocked` (rozhodnutí 5) a kvalifikace zopakuje scénáře pod zátěží s výpisem příčiny.

Zbývající riziko:
- Cizí handle držený déle než 315 ms vede dál k selhání zápisu. U obnovy to znamená bezpečný stav `Blocked`, u modulů hlášenou chybu uložení. Trvale odepřený zápis (například soubor jen pro čtení) selže až po 315 ms.
- `ExplorerSettings.Save` a jiná místa s vlastním `File.Move` zůstávají beze změny. Workspace převezme sdílenou publikaci v D4.5.
- `IndexSearch.Release` už dříve obsahoval omezené opakování při SQLite chybě 10 po zabitém zapisovateli. Diagnostika ho vysvětluje.
- Produkční `WorkerClient` po `Kill()` také čeká přes `WaitForExitAsync`. Worker XML používá jen roury a nesahá na katalog ani na soubory, proto se v D4.1 nemění. Pro koordinaci procesů platí pravidlo kontraktu níže.

##### Inventář zapisujících cest

Audit prošel aktuální kód (`43998a0`): volání `Use`, `OpenIndexSession`, `BeginTransaction`, zámkové soubory, `File.Move` a odložené ukládání modulu. Zjištění D1 platí. Upřesnění a nové nálezy jsou v tabulce. Sloupec „Brána“ popisuje navržený stav pro D4, dnes se katalog ani workspace brány neúčastní.

| Zapisující cesta | Zámky a transakce dnes | Brána a značka v D4 |
|---|---|---|
| **Inicializace a migrace.** Konstruktor `FeedCatalog` (`Catalog.cs`) otevře `BEGIN IMMEDIATE` i bez migrace, založí nebo migruje v1→v14, spustí `quick_check` a `foreign_key_check` a po COMMIT přepne WAL. Volá ho `UpdateScheduler.OpenAsync` a znovu konzumní smyčka po chybě `Sqlite11/26/IndexIntegrity` (`verifyAgain`). `OpenAsync` navíc drží `staging/updates.lock` a handle `feed.db` (`OpenOrCreate`, sdílení bez mazání) po celý život plánovače. | Jedna transakce. Drží se jen SQLite zámek, `updates.lock` ho obklopuje jen při startu. Konstruktor je zapisovač. Handle `feed.db` vytvoří prázdný soubor, pokud chybí. | Migrace v15 a inicializace pod bránou ve stejné transakci, která založí značku. Ověřovací otevření bez změny dat nezapisuje. Chybějící katalog nezakládá ani handle plánovače, dokud neprojde zotavení obnovy. Odpovídá D4.2. |
| **`Catalog.Use` a doménová API.** Skupiny, feedy, zdroje, schválení (`ApproveSource`), registrace a odstranění, `ConfigureFeed` s trezorem DPAPI, sémantické schéma, mapovací revize, klíče, editor (`SaveEditorDraft`, `ConfirmEditorDraft`), `ConfigureSemanticIndex`, `SaveUpdatePolicy`, import a export. | `Use(write:true)` je jedna `BEGIN IMMEDIATE` transakce s výchozím busy timeoutem SQLite. `ConfigureFeed` zapisuje soubor trezoru před transakcí a po chybě ho uklízí. | Celá doménová operace drží bránu jen kolem `Use`. Značku zvyšuje společný commit v `Use`. Zápis do trezoru patří do stejného okna brány. |
| **Plánovač.** `EnqueueJobs`, `Consume` a `StopAsync` zapisují `UpdateAttempts` (`StoreAttempt`, `Finish`, `SaveAttempt`). Zastavení zapisuje zrušené pokusy. Watchery a časovač řadí práci. | Krátké transakce `Use`. `lock(gate)` v paměti je při `StoreAttempt` vnější vůči SQLite. | Zápis pokusu je zápis místního stavu: brána kolem `Use` a zvýšení značky. Paměťový zámek plánovače se nikdy nedrží při čekání na bránu (čekání jen s omezeným časem, nebo zápis až mimo `lock`). Odpovídá D4.4 a D5. |
| **Akvizice a pracovní žurnál.** `FeedAcquirer.AcquireAsync`, `RecoverAsync`, `WorkJournal` (`WorkFiles`, `SnapshotFiles`, pokusy, validátory). | `staging/acquisition.lock` (výhradní, čeká po 50 ms) po celou akvizici včetně sítě. Uvnitř krátké `Use`. Soubory ve `staging` a `snapshots` se publikují mezi transakcemi. | Síť a stahování probíhají bez brány. Brána drží jen krátká publikační okna (registrace souboru, přesun, zápis). Žurnál `WorkFiles` zůstává bezpečnou hranicí pro zotavení. |
| **Indexace a publikace generací.** `FeedIndex.BuildAsync` a `BatchWriter.Write` (vlastní session mimo `Use`, `BEGIN IMMEDIATE` po dávkách, busy timeout 1 s), `RecoverIndex`, `ActivateGeneration`, `AcceptReviewAsync`, `RejectReview`, měření délek a evidence vynechání (`RecordValueLengths`, `RecordValueOverflow`). | `staging/index-writer.lock` po celou stavbu (minuty) a nad ním SQLite po dávkách. Aktivace je jedna `Use`. | `index-writer.lock` je koordinační zámek nad bránou. Každá dávka a aktivace získá bránu krátce. Značka se zvyšuje v transakci dávky, ne po řádcích. |
| **Údržba a retence.** `MaintainAsync` (start plánovače, ruční údržba), `DeleteGeneration`, `ClearIndexRows`, mazání snapshotů a `wal_checkpoint(PASSIVE)`. | Pořadí `acquisition.lock` → `index-writer.lock` → krátké `Use`. Mazání souboru snapshotu probíhá mezi dvěma transakcemi (`Deleting` → `Missing`). Checkpoint mimo transakci. | Stejné pořadí koordinačních zámků. Každá dávka mazání drží bránu krátce. Checkpoint data nemění a značku nezvyšuje, pod výhradní bránou obnovy neběží. Retence se během obnovy a před místní aktivací politiky nespustí (D4.4). |
| **Piny generací.** Vyhledávání a historie (`IndexSearch.OpenSession`, `HistoryCatalog`) vkládají a mažou `GenerationPins`. `RenewCore` má vlastní `BEGIN IMMEDIATE` mimo `Use`. `Release` opakuje SQLite chybu 10. | Bez souborového zámku, `lock(leaseGate)` v paměti. Obnovuje se v intervalu po celou dobu otevřeného vyhledávání. | Piny jsou krátkodobé zápůjčky mimo projekci obnovy. Nezvyšují značku, aby otevřené vyhledávání trvale nezneplatňovalo náhled. Pod výhradní bránou obnovy jsou zakázané. Obnova je dovolí až po vypuštění vyhledávání (D5) a projekce ochrany s nimi počítá. |
| **Potvrzení revizí a strukturální monitoring.** `Confirm`, `Observe`, `ObserveCachedMappingStructure`, `RecordMappingStructure`, `MarkStructureEvents`, `MarkStructureObservation`, `StoreValueLengths`. Analýza mapování zapisuje i bez indexace. | Krátké `Use`. | Brána kolem `Use` a zvýšení značky. Jde o místní stav, který revize katalogu sleduje. |
| **Workspace.** `ExplorerWorkspace` ukládá přes časovač (350 ms), řetěz `_settingsWork` a `ExplorerSettings.Save`. Profilové akce exportu, obrázků a obohacení volají stejné uložení. `StopAsync` provede poslední flush. | Bez zámku. `Save` porovná bajty s načtenou podobou a pak volá `File.Move`. Mezi porovnáním a přesunem může jiný zapisovatel publikovat novou verzi, kterou modul přepíše. | Uložení přes `DocumentFile` s očekávanou revizí pod bránou (D4.5). Kontrolu revize provede těsně před publikací. Po obnově a při `Blocked` stará instance neuloží (D5). |
| **Ukončení modulu a procesů.** `ExplorerWorkspace.StopCoreAsync` (flush, zrušení, vypuštění čtení, zastavení prohlížeče, mapování, hledání, analýzy a plánovače), `UpdateScheduler.Close` (watchery, handle `feed.db`, `updates.lock`), `WorkerClient` (job object, `Kill()` a `WaitForExitAsync`), analytická úložiště s `owner.lock`. | Zastavení zapisuje zrušené pokusy a poslední workspace. | Zastavení nesmí zahájit novou práci. Rozpracované zápisy dokončí pod normálními pravidly. Konec procesu se prokazuje jen signálem handle procesu. Analytické databáze se neobnovují, jen se zavřou. |

##### Kontrakt zamykání

1. **Třídy zámků.**
   - **Přijetí zápisu:** `RecoveryLifecycle` v paměti. Neblokuje.
   - **Koordinační zámky:** dlouhodobé zámky modulu, které vlastní práci. XML používá `staging/updates.lock` → `staging/acquisition.lock` → `staging/index-writer.lock`.
   - **Globální brána:** `Recovery/restore.lock`, výhradní a mezi procesy.
   - **Zámky úložiště:** `*.write.lock` dokumentu a SQLite `BEGIN IMMEDIATE`.
2. **Jediné pořadí:** přijetí → koordinační zámky v uvedeném pořadí → globální brána → zámek dokumentu nebo SQLite transakce. Uvolnění probíhá v opačném pořadí. Kdo drží bránu, nesmí čekat na koordinační zámek. Smí ho jen zkusit získat bez čekání (`FileShare.None` bez opakování) a při neúspěchu operaci odmítnout. Tím nemůže vzniknout cyklus čekání.
3. **Krátká brána.**
   - Brána se drží jen kolem publikace. Nikdy ne přes síť, čtení zdrojů, parsování ve workeru, výpočet indexu, `await` nebo UI.
   - Brána je vázaná na vlákno (`ReentrantWriterGate`) a celé okno publikace proběhne synchronně.
   - Čekání na bránu je omezené. Kdo ji nezíská, vrátí obsazenost (`WriterBusy`) a dávka se nezapíše.
   - Busy timeout SQLite pod bránou je krátký (návrh 2 s). Kooperující zapisovatele vylučuje brána, takže `SQLITE_BUSY` znamená nekooperujícího zapisovatele nebo kontrolu bez brány a zápis selže.
4. **Obnova.**
   - Obnova uzavře přijetí a vypustí práci modulu (D5). Pak bez čekání získá koordinační zámky XML, čímž prokáže, že plánovač, akvizice ani indexace neběží. Teprve potom vstoupí do výhradní brány koordinátoru.
   - Zámky drží přes `Prepare`, `Apply`, `Archive` i rollback. Uvolní je až po terminálním stavu žurnálu.
   - Nedostupný koordinační zámek obnovu odmítne před prvním zápisem.
5. **Dokončení a zastavení rozpracované práce.**
   - Dávka indexu, mazání v údržbě i akvizice kontrolují přijetí před každým oknem brány. Po uzavření příjmu dokončí rozpracované okno, další nezačnou a vrátí se přes `Canceled`.
   - Obnova pracovních souborů (`WorkFiles`) a generací (`Building` → `Failed`) zůstává startovním krokem před otevřením plánovače, nikoli během obnovy.
   - Neúspěšné vypuštění v časovém limitu obnovu odmítne.
6. **Blokování nových zápisů.**
   - `RestoreGate.EnterWriter` odmítá, dokud existují `pending` nebo `active`. `RecoveryLifecycle.EnterWriter` odmítá ve stavech `_operating`, `_blocked` a `_restartRequired`. Obojí platí pro katalog, workspace i trezor.
   - Ověřovací otevření katalogu (`verifyAgain`) je čtení bez zápisu a nesmí běžet pod výhradní bránou obnovy.
7. **Zastaralý zápis workspace.**
   - Každé uložení publikuje přes `DocumentFile` s revizí, kterou modul naposledy načetl nebo uložil, uvnitř brány.
   - Obnova mění revizi, takže starý časovač, flush při zastavení i profilové dialogy dostanou `DocumentChangedException` a nic nepřepíšou.
8. **Procesy.**
   - Zapisuje jen proces Shellu. Worker XML parsuje přes roury a katalog nezná.
   - Ukončený proces se považuje za uvolněný až po signálu jeho handle (`WaitForExit`), ne po `HasExited` ani `WaitForExitAsync`. Teprve pak smí zotavení číst jeho úložiště.
   - Druhá instance Shellu nad stejnými daty neotevře plánovač (`updates.lock`) ani bránu. Přechodná chyba zámku nebo zkrácení po pádu cizího procesu se nesmí uložit jako trvalé `Blocked` (rozhodnutí 5).
9. **Odpovědnost za značku.**
   - Každá transakce, která mění projekci revize (konfigurace, místní stav, historie, generace), zvýší značku ve stejné transakci.
   - Zajišťuje to společný commit katalogu použitý v `Use`, `BatchWriter.Write`, migraci a inicializaci. `RenewCore` a piny se ze značky vyjímají.
   - Statický test v D4.2 vyžaduje, aby každé `BeginTransaction` v katalogu procházelo přes tento commit.

##### Příprava D4.2–D4.7

| Blok | Rozhraní a obsah | Akceptační kritéria |
|---|---|---|
| **D4.2** Migrace, značka a revize | Schéma v15. Malá tabulka značky (`sequence`, `operation`) a společný commit katalogu se zvýšením značky. `FeedCatalog` rozliší ověřovací otevření bez zápisu od zápisového otevření. Migrace v14→v15 proběhne v jedné transakci pod bránou a po ověřené kopii SQLite `BackupDatabase` (sdíleno s D4.3). Revize katalogu je `xml-catalog-v15:` s otiskem projekce a značkou. Cílová revize se počítá z výsledných dat a předem známé značky `operationId`. | Starší sestavení katalog v15 odmítne (`UnknownCatalog`), takže nezapisuje bez značky. Statický test pokryje každou zapisující transakci. Zápis se stejným logickým obsahem mění revizi, obnova pinu ji nemění. Pád během migrace zanechá v14 nebo úplný v15. |
| **D4.3** Ochranné kopie a kapacita | `Preflight` sečte velikost katalogu a WAL, kopie, růstu WAL při aplikaci, workspace, dočasných souborů a žurnálu na skutečných svazcích. Úložiště kopií v `Recovery` je soukromé. Kopie katalogu vzniká přes `BackupDatabase`, kopie workspace z přesných bajtů nebo jako doklad absence. `VerifyRecoveryCopy` otevře kopii jen pro čtení a ověří `application_id`, schéma, `integrity_check`, FK a původní revizi. Kopie podléhají retenci. | Nedostatek místa odmítne obnovu před první publikací. Kopie odpovídá původní revizi včetně místního stavu a historie. Poškozená kopie zablokuje aplikaci. Limit a retence kopií jsou zdokumentované a otestované. |
| **D4.4** Aplikace katalogu a ochrana generací | `XmlRestoreTarget.Apply` pod bránou a koordinačními zámky přísně přečte kandidáta (`XmlRestorePlanDocument.Read`, formát, verze, limity, duplicitní klíče). V jedné `BEGIN IMMEDIATE` znovu ověří `Original`, znovu spustí `XmlBackupValidation` a `XmlRestoreFinal.Verify` nad živým stavem a zapíše katalog, `SourceOrders`, `Requirements` (pozastavení), `Removals`, `Protections`, resety a značku. Ochrana generací a snapshotů se zapíše jako místní stav vyřazený z retence. | Aplikace nepřidá nic mimo kandidáta a nic z něj nevynechá. Žádná retence, akvizice ani aktivace neproběhne. Chráněné generace a jejich snapshoty a těla přežijí údržbu. Pád před a po COMMIT dá přesně `Original` nebo `ExpectedRevision`. |
| **D4.5** Workspace a místní stav | Cíl workspace publikuje přes `DocumentFile` s očekávanou revizí. `ExplorerSettings.Save` přejde na stejnou publikaci pod bránou. Místní oprávnění (tajný odkaz, síťová důvěra, schválení HTTP a přesměrování) zůstanou jen nezměněným zdrojům. Trezor se během obnovy nemění. Skutečná identita souborových cest se ověří přes handle (`GetFinalPathNameByHandle`, sériové číslo svazku a ID souboru) proti chráněným kořenům. Junction, mapovaná jednotka a UNC k tomuto počítači se rozpoznají. Síťová cesta zůstane čekat na místní schválení. | Zastaralý flush nic nepřepíše. Přemapovaný nebo nový zdroj nemá převzaté oprávnění. Junction nebo mapovaná cesta do chráněného úložiště se odmítne. Uložená podoba workspace dodrží 512 KiB. |
| **D4.6** Rollback a zotavení | Rollback obnoví jen změněnou projekci z ověřené kopie v jedné transakci včetně značky. Původně chybějící katalog se odpojí do chráněného umístění. Zotavení rozliší přechodnou nedostupnost (zámek, sdílení, `SQLITE_IOERR_TRUNCATE` po pádu cizího procesu) od prokázané neshody. Pouze neshoda uloží `Blocked`. | Injekce pádu skutečného procesu před a po COMMIT katalogu, mezi katalogem a workspace, během rollbacku a při zaplnění svazku. Čekání na signál handle. Opakované zotavení je idempotentní. Přechodná chyba nevede k trvalému `Blocked`. |
| **D4.7** Kvalifikace | Integrační průchod od obálky po aplikaci a rollback na reálném katalogu v14/v15 a workspace 1/2, bezpečnostní scénáře (cizí změna, zastaralý editor, junction, UNC, neplatný kandidát) a výkonnostní kvalifikace opakovaného čtení. Náhled dnes čte katalog pětkrát. Agregace historie čtou `ObservationRevisions` a `StructureComparisons` celé. | Měření na referenčním katalogu z D2 (5 957 288 bajtů přenosného katalogu, 510 revizí) a na syntetickém velkém katalogu s rozpočty času a paměti. Rozhodne se o indexu podle revize v migraci v15. Kompletní regresní sada před dokončením D4. |

##### Rozhodnutí před D4.2

1. **Model globální brány.** Doporučuji ponechat výhradní `restore.lock` s omezeným čekáním a krátkými okny publikace. Varianta se sdíleným zámkem pro zapisovatele a výhradním pro obnovu (`LockFileEx`) by zmenšila soupeření modulů, ale změnila by kvalifikovaný kontrakt SPB-05 a všech klientů.
2. **Pořadí zámků.** Schválit pořadí koordinační zámky → brána → úložiště, pouze zkušební získání koordinačních zámků pod bránou a krátkou bránu kolem každé dávky indexu. Tím se mění dosavadní popis `RecoveryLifecycle.EnterWriter` („před jakýmkoliv zámkem úložiště“): koordinační zámky modulu leží nad bránou.
3. **Rozsah značky.** Značku zvyšují všechny změny projekce. Piny a jejich obnova se vyjímají. Ochranu proti obejití zajistí společný commit a statický test. Triggery SQLite nad konfiguračními tabulkami jsou možná doplňková pojistka.
4. **Okamžik migrace v15.** Doporučuji migraci při otevření modulu, chráněnou ověřenou kopií. Všichni zapisovatelé pak pracují nad v15 a starší sestavení katalog odmítne. Vydání bude vyžadovat novou verzi dotčených komponent. Alternativou je migrace až při první obnově, ale pak by běžné zápisy musely podporovat v14 bez značky.
5. **Přechodné chyby při zotavení.** Doporučuji, aby zotavení ukládalo `Blocked` jen při prokázané neshodě. Přechodná nedostupnost ponechá `pending`, zápisy dál blokuje a nabídne opakování. Dnes každá výjimka během zotavení zapíše `Blocked` natrvalo.
6. **Workspace přes `DocumentFile`.** Schválit změnu ukládání workspace v D4.5, která uzavře okno mezi kontrolou a publikací.

#### Schválená rozhodnutí po D4.1

Uživatel 4. 12. 2026 schválil a uzavřel D4.1 na `11a0841` a potvrdil rozhodnutí 1–6:

1. Zůstává výhradní `restore.lock` s omezeným čekáním. Model se sdíleným a výhradním zámkem se nezavádí.
2. Pořadí zámků je: přijetí zápisu → koordinační zámky modulu → globální brána → zámek dokumentu nebo SQLite transakce. Pod globální bránou se koordinační zámky získávají výhradně bez čekání.
3. Piny generací nezvyšují transakční značku, ale globální brána je chrání dál. Primárním mechanismem je společný commit a audit všech zapisujících cest. Triggery se mohou doplnit po vyhodnocení jejich přínosu a režie.
4. Katalog se migruje na v15 při otevření modulu s ověřenou ochrannou kopií. Nové verze komponent se vyřeší při vydání.
5. Přechodná nedostupnost při zotavení nesmí automaticky vést k trvalému `Blocked`. Zůstane `pending`, další zápisy zůstanou blokované a bude možný bezpečný opakovaný pokus. Prokázaná neshoda nebo stav, jehož konzistenci nelze bezpečně ověřit, dál zabrání obnově i běžným zápisům. Podrobnosti implementuje D4.6.
6. Workspace přejde na `DocumentFile` v D4.5.

Diagnostické artefakty D3 a D4.1 zatím zůstávají. ESET se eviduje jako pravděpodobný, nikoli prokázaný původce vnějšího zásahu.

#### Schválený rozsah SPB-07D.4.2

Výchozí commit je `11a0841` na větvi `feature/settings-profiles-backup`. Cílem je bezpečný transakční základ pro skutečnou obnovu katalogu.

- **Rozsah.**
  - Schéma katalogu v15 s transakční značkou (`sequence`, `operation`).
  - Společný commit pro všechny relevantní zapisující transakce. Značka se mění ve stejné transakci jako data, včetně přímých cest mimo `Catalog.Use`, zejména dávkových zápisů indexu. Piny generací značku nemění.
  - Ověřovací otevření katalogu oddělené od zapisující inicializace.
  - Revize katalogu se schématem, obsahovým otiskem a transakční značkou. Kontrakt pro výpočet `ExpectedRevision` budoucí aplikace obnovy.
- **Migrace.**
  - Migrace v14 → v15 probíhá pod schválenou bránou a po vytvoření ověřené konzistentní SQLite kopie.
  - Hlídá se integrita, cizí klíče, kapacita, WAL a bezpečné chování při přerušení. Minimální mechanismus ochranné kopie je znovupoužitelný základ D4.3.
  - Po neúspěšné migraci katalog nesmí zůstat částečně převedený.
  - Starší sestavení katalog v15 odmítne bez zápisu. Read-only export a plánování rozlišují v14 a v15.
- **Ověření.**
  - Migrace existujícího katalogu s reálnými daty a inicializace nového katalogu.
  - Ochranná kopie a její ověření. Odmítnutí migrace při nedostatečné kapacitě nebo neplatné kopii.
  - Změna značky při relevantním zápisu, i při zápisu stejného logického obsahu. Neměnná značka při obnovování pinů.
  - Atomická vazba značky a dat při rollbacku transakce. Zneplatnění náhledu po relevantním zápisu.
  - Audit všech `BeginTransaction` a přímých zapisujících cest. Zachování exportu a plánovací vrstvy D3.
  - Release build, cílené nové testy a relevantní regrese XML exportu, obnovy a katalogu.
- **Hranice.**
  - D4.2 neimplementuje skutečnou aplikaci obnovy ani produkční aktivaci. Předčasné zavedení v15 do běžného vydání není povolené.
  - Po dokončení se aktualizuje dokumentace a stav předání. Následuje samostatný commit SPB-07D.4.2 a push do pracovní větve. D4.3 začne po společném review.
  - `main`, verze komponent a `artifacts/current/` se nemění.

#### Implementace SPB-07D.4.2

Změny jsou v knihovně katalogu a v revizích modulu. Produkční volající zatím migraci nespouští. [Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [Značka, migrace a kopie](../src/RadimHub.XmlFeeds/CatalogMarker.cs) · [Revize](../src/Modules/XmlFeedExplorer/XmlRestorePlan.cs) · [Testy D4.2](../tests/RadimHub.XmlFeeds.Tests/CatalogMarkerChecks.cs)

1. **Schéma v15 a značka.**
   - Tabulka `CatalogMarker` má jediný řádek `id=1` se sloupci `sequence ≥ 1` a `operation` (GUID ve formátu `N` nebo `NULL`). Její definice je pevná.
   - Katalog v15 bez tabulky značky se odmítne jako `UnknownCatalog`. Jiná definice, jiný počet řádků nebo neplatná operace se odmítnou jako `DamagedCatalog`.
   - Dosavadní testy, které nastaví `user_version=15` bez značky jako neznámou verzi (`Checks`, `HistoryHardening`, `InvalidStores`), proto platí beze změny.
2. **Společný commit.**
   - `Session.Begin` si zapamatuje schéma a `total_changes()` na začátku transakce.
   - `Session.Commit` na v15 zvýší značku ve stejné transakci, pokud transakce změnila jiné řádky než piny nebo nese identifikovanou operaci. Prázdná operace bez změněného řádku se tak také projeví.
   - Používají ho `Use`, nový `Use(operation)`, `BatchWriter.Write` (každá dávka indexu), `RenewCore`, zapisující inicializace, migrace i čtecí transakce.
   - Všech osm zápisů `GenerationPins` (otevření, obnova a uvolnění lease, mazání prošlých pinů) jde přes `Session.PinExec` a do počtu změn se nezapočítává.
   - Zápis stejného logického obsahu (upsert nebo `UPDATE` se stejnými hodnotami) značku mění. Čtení a zápis bez zasaženého řádku ji nemění.
   - Když zvýšení značky selže (například chybí řádek), vrátí se celá transakce včetně dat.
   - `Use(operation)` na v14 odmítne (`CatalogMarkerUnavailable`).
3. **Ověřovací a zapisující otevření.**
   - Konstruktor nejdřív v odložené transakci přečte identitu.
   - Katalog v podporovaném aktuálním schématu (v14, nebo v15 s platnou značkou) se jen ověří v odložené transakci (`quick_check` a FK) a nic se nezapíše. `journal_mode=WAL` se nastaví jen tehdy, když chybí. Ověření tedy proběhne i vedle jiného otevřeného zapisovatele.
   - Nový nebo starší katalog projde zapisující inicializací v `BEGIN IMMEDIATE` jako dosud.
   - `FeedCatalog.Verify` nikdy nezapisuje a katalog, který vyžaduje inicializaci, odmítne (`CatalogMigrationRequired`). Používá ho opakované ověření v plánovači (`verifyAgain`).
4. **Aktivace v15.**
   - Migrace proběhne jen s interní volbou `CatalogUpgrade`, která nese vstup do brány zapisovatelů a adresář ochranných kopií.
   - Bez ní zůstává produkční chování beze změny: nový katalog vzniká jako v14 a v14 se nemigruje.
   - Produkční volající volbu nepředává, takže se v15 do běžného vydání nedostane.
   - S volbou vzniká nový katalog rovnou jako v15 se značkou `(1, null)`, bez kopie a pod bránou.
   - Testy `RadimHub.Tests` potřebují interní API, proto knihovna katalogu nově zpřístupňuje interní typy i tomuto testovacímu sestavení (`InternalsVisibleTo`).
5. **Migrace v14 → v15.** Proběhne v jediné transakci v tomto pořadí:
   1. Volající drží koordinační zámky modulu (v produkci `updates.lock`).
   2. `EnterWriter` vstoupí do brány zapisovatelů.
   3. `BEGIN IMMEDIATE`.
   4. Znovu se ověří identita. Katalog, který mezitím převedl jiný proces na v15, se jen ověří.
   5. Kontrola WAL (`WalUnavailable`), `quick_check` a FK zdroje.
   6. Ochranná kopie.
   7. Vytvoření značky a `user_version=15`.
   8. Znovu `quick_check`, FK a značka `(1, null)`.
   9. COMMIT.

   Výsledky selhání:
   - Selhání před COMMIT vrátí transakci, takže zůstane nedotčená v14, a kopii smaže.
   - Selže-li samotný COMMIT, kopie zůstane, protože commit mohl dopadnout.
   - Pád procesu před COMMIT zanechá v14 a ověřenou osiřelou kopii. Pád po COMMIT zanechá úplnou v15.
6. **Ochranná kopie (`CatalogCopy`, znovupoužitelný základ D4.3).**
   - Kopii čte druhé, jen pro čtení otevřené spojení přes `BackupDatabase`, zatímco migrace drží zápisový zámek. Ve WAL je kopie přesně ten potvrzený stav, který vidí transakce, a nikdo mezitím nezapíše.
   - Před zápisem se ověří volné místo na svazku cíle: velikost DB + max(10 %, 16 MiB) (`CatalogCopy.Required`). Zdroj volného místa lze v testu podvrhnout.
   - Soubor `feed.v14.{UTC}.{guid}.db` vzniká přes `CreateNew` se `synchronous=FULL` a přepne se na `journal_mode=DELETE`, aby nezávisel na `-wal`.
   - Ověření kopie probíhá jen pro čtení: `application_id`, `user_version`, režim žurnálu, `page_count`, úplný `integrity_check`, FK a obsahový otisk shodný se zdrojem.
   - Neplatná kopie se smaže a migrace selže s `CatalogCopyInvalid`.
7. **Revize a obsahový otisk.**
   - `FeedCatalog.ContentHash` je přesunutý z modulu se stejnou serializací, takže stamp v14 se nezměnil.
   - `ReadBackupSnapshot` přijme v14 i v15 a značku v15 čte ve stejné transakci. Pole `CatalogSchema` a `Marker` nejsou součástí projekce.
   - v15 bez značky odmítne jako `XmlBackupCatalogVersion`, poškozenou značku jako `XmlBackupCatalogIntegrity`.
   - Stamp v14 je `xml-catalog-v14:{obsah}`, stamp v15 `xml-catalog-v15:{sequence}:{operation|-}:{obsah}` (nejvýše asi 135 znaků).
   - Export ani plánování se mezi v14 a v15 neliší. Revize je ale odliší, takže náhled spočítaný nad v14 migrace zneplatní.
8. **Kontrakt `ExpectedRevision`.**
   - `XmlRestoreRevisions.ExpectedCatalog(original, target, operationId)`: aplikace v D4.4 ověří `Original` a zapíše celou cílovou projekci v jediné transakci `Use(operationId)`.
   - Značka tak vzroste právě o jedna a ponese operaci. Obsahový otisk se počítá z projekce výsledných dat, nikoli ze značky.
   - Pro původní katalog v14 kontrakt odmítne (`XmlRestoreCatalogMarkerRequired`), protože před aplikací musí proběhnout migrace.
   - `XmlRestoreTarget.ExpectedRevision` dál odmítá až do D4.4.
9. **Audit zapisujících cest.** Statický krok testu `d42` prochází zdroje knihovny katalogu a vyžaduje:
   - `BeginTransaction` jen v `Session.Begin` a v `AnalyticalStore`. `AnalyticalStore` je soukromá pomocná DB ve `staging/analysis`, ne katalog.
   - Přímé `Commit` a přiřazení `Tx` jen v `Session` a `AnalyticalStore`.
   - Uzavřený výčet míst, kde vznikají relace a spojení (`new Session`, `OpenIndexSession`, `new SqliteConnection`).
   - Všech osm zápisů pinů přes `PinExec`, a `PinExec` nezapisuje do jiné tabulky.

   Prověřená místa vzniku spojení:
   - `Use` a `Use(operation)` pro všechny doménové zápisy;
   - `BatchWriter.Write`;
   - `RenewCore`, který mění jen piny;
   - čtecí transakce hledání, odložená a bez zápisu;
   - spojení jen pro čtení v `ReadBackupSnapshot` a při ověření kopie;
   - konstruktor;
   - kontrolní bod WAL v údržbě, který nemění data.

#### Schválený rozsah SPB-07D.4.3

Uživatel 4. 12. 2026 schválil a uzavřel D4.2 na `a4572bd`. Logy `artifacts/d42-*.log` zůstávají pro závěrečnou kvalifikaci migrace a testů pádu procesu. Výchozí commit D4.3 je `a4572bd` na větvi `feature/settings-profiles-backup`.

- **Ochranná kopie katalogu.**
  - Rozšíří se stávající `CatalogCopy`, druhý mechanismus záloh SQLite nevznikne.
  - Kopie vzniká přes `BackupDatabase`, správně zahrne data z WAL a je samostatně použitelný soubor.
  - Ověří se `application_id`, schéma, integrita a cizí klíče. Ověřuje se celá původní revize včetně transakční značky.
  - Kopie má SHA-256 celého souboru a velikost. Před označením za připravenou se trvale zapíše na disk.
  - Ověřenou kopii nelze nahradit, změnit ani zaměnit.
  - Kopie obsahuje místní nepřenositelná data. Zůstává v chráněném místním úložišti a nesmí se zaměnit s přenosnou uživatelskou zálohou.
- **Kopie workspace.**
  - Přesná bajtová kopie `workspace.json` ověřená SHA-256 a původní revizí.
  - Zachová se rozlišení existujícího a chybějícího workspace. Kvůli kopii chybějící workspace nevznikne.
  - Kde je to možné, použije se infrastruktura `RadimHub.Storage` a `RadimHub.Restore`.
- **Kapacitní preflight.**
  - Počítá s místem pro úplnou kopii katalogu, WAL a dočasné soubory SQLite, kandidáta, kopii a publikaci workspace, žurnál obnovy a bezpečnostní rezervu.
  - Každý místní svazek se posuzuje zvlášť, když se data a úložiště obnovy liší.
  - Výpočty kapacity a transakční čítač jsou chráněné proti přetečení.
  - Nedostatek místa zastaví obnovu před jakoukoli změnou aktivních dat.
- **Integrace s koordinátorem.**
  - `Preflight`, `CreateRecoveryCopy` a `VerifyRecoveryCopy` dodržují pořadí zámků z D4.1.
  - Kopie jsou vázané na konkrétní operaci a původní revize. Změna místního stavu během přípravy obnovu zastaví.
  - `Apply` a `RestoreOriginal` zůstávají neaktivní.
- **Životní cyklus.**
  - Rozlišují se migrační, aktivní, dokončené a ověřené, neúplné po pádu a poškozené nebo neověřitelné kopie. Připraví se jejich inventář a pravidla bezpečného úklidu.
  - Aktivní, blokované ani neověřitelné kopie se nikdy nemažou automaticky.
  - Limit retence se jen navrhne k review. Bez schválení se nic automaticky nemaže.
- **Ověření.**
  - Cílené testy:
    - konzistentní kopie v15 s aktivním WAL;
    - zachování místní historie, oprávnění a potvrzení;
    - ověření původní značky;
    - poškozená, zaměněná a po ověření změněná kopie;
    - nedostatek místa na jednotlivých svazcích;
    - selhání zápisu nebo flush;
    - přerušení procesu během přípravy kopie;
    - existující a chybějící workspace;
    - změna původní revize během přípravy;
    - zachování aktivních dat při každém selhání preflightu.
  - Následuje Release build, nové cílené testy a relevantní regrese ochranných kopií, migrace a sdíleného `RestoreCoordinator`.
- **Hranice.**
  - Žádná skutečná obnova konfigurace, invalidace generací ani rollback aktivních dat.
  - Problémy testovacího workeru s dostupností .NET se evidují pro kvalifikaci. Jeho produkční izolace se bez důvodu nemění.
  - Po dokončení se aktualizuje dokumentace a stav předání. Následuje samostatný commit SPB-07D.4.3 a push do pracovní větve. D4.4 začne po společném review.
  - `main`, verze komponent a `artifacts/current/` se nemění. Produkční obnova, automatické zálohy a aktivace migrace v15 zůstávají neaktivní.

#### Implementace SPB-07D.4.3

Změny jsou v knihovně katalogu, v cíli obnovy XML a ve sdíleném koordinátoru. Nic z toho není produkčně registrované. [Kopie katalogu](../src/RadimHub.XmlFeeds/CatalogCopy.cs) · [Cíl obnovy XML](../src/Modules/XmlFeedExplorer/XmlRestorePlan.cs) · [Kapacita a zápis kopií](../src/RadimHub.Restore/RestoreCapacity.cs) · [Koordinátor](../src/RadimHub.Restore/RestoreCoordinator.cs) · [Inventář](../src/RadimHub.Restore/RecoveryArtifacts.cs) · [Testy XML](../tests/RadimHub.Tests/XmlRestoreRecoveryCopyTests.cs)

1. **Ochranná kopie katalogu (`CatalogCopy` v samostatném souboru).** Migrace D4.2 i cíl obnovy používají stejný `CatalogCopy.Write`. Kopie vzniká takto:
   1. Složka kopie musí existovat. Ověří se, že cesta nevede přes odkaz a že jde o místní pevný svazek.
   2. Zdroj se otevře podle stavu katalogu:
      - **Živý katalog** (s `-wal` nebo `-shm`) se čte spojením jen pro čtení přes WAL. `BackupDatabase` drží po celou dobu kopírování jeden čtecí snímek, takže kopie obsahuje přesně potvrzený stav včetně rámců ve WAL.
      - **Studený katalog** se otevře `immutable` a zároveň se drží handle se sdílením jen pro čtení, který zapisovatele vyloučí. Na konci `CheckCold` ověří, že nevznikl `-wal`, `-shm` ani `-journal`.
      - Rollbackový žurnál zdroje znamená nedokončený cizí zápis a kopie se odmítne (`CatalogBusy`).
   3. Kapacitní kontrola cílového svazku (`Required` = velikost DB + max(10 %, 16 MiB), s kontrolou přetečení).
   4. Soubor se zarezervuje přes `CreateNew`. Existující soubor, tedy i už ověřenou kopii, nelze přepsat.
   5. `BackupDatabase` se `synchronous=FULL`, přepnutí na `journal_mode=DELETE` a `Flush(true)`.

   Při jakémkoli selhání se kopie i její `-journal` smažou.
2. **Ověření kopie (`CatalogCopy.Inspect`) probíhá jen pro čtení.**
   - Postranní soubor (`-journal`, `-wal`, `-shm`) se odmítne dřív, než ho SQLite vůbec přečte.
   - Velikost a SHA-256 souboru se zjistí před ověřením i po něm. Změna během ověření skončí `CatalogCopyChanged`.
   - Kopie se otevře s `immutable=1`, takže ověření do ní nikdy nezapíše.
   - Ověří se `application_id`, režim `delete`, úplný `integrity_check`, `foreign_key_check`, schéma 14 nebo 15, značka v15, obsahová projekce a počet stránek.
   - Každé selhání vede na `CatalogCopyInvalid`.
3. **Migrační kopie a manifest.**
   - Migrační kopie `feed.v{schéma}.{UTC}.{guid}.db` dostane po úspěšném `Inspect` manifest `{kopie}.manifest.json` (formát 1, účel `migration`, název, velikost, SHA-256, schéma, značka, obsah, stránky, čas). Manifest se zapisuje přes `CreateNew` a `WriteThrough`. Teprve manifest označuje kopii jako připravenou.
   - `VerifyManifest` porovná název, velikost a otisk s manifestem a spustí `Inspect`.
   - `Inventory` adresář jen čte a třídí položky na `Ready`, `Incomplete` (kopie bez manifestu), `Damaged` (neshoda nebo neověřitelnost) a `Unclassified` (cizí položka, složka nebo odkaz).
4. **Cíl XML.**
   - `XmlRestoreTarget` nově implementuje `Preflight`, `CreateRecoveryCopy`, `VerifyRecoveryCopy` a volitelné rozhraní `IRestoreCapacity`.
   - **`Preflight`:**
     - Přijme jen kandidáta vlastního cíle, tedy formát plánu, cíl `catalog` nebo `workspace` a `blocked=false`. Neplatný JSON skončí `InvalidDataException`.
     - Ověří místní umístění (`LocalStoragePath`).
     - Existující katalog musí být v15 se značkou (`XmlRestoreCatalogMarkerRequired`). Značka nesmí být na `long.MaxValue` (`CatalogMarkerExhausted`).
     - Zapisovatelnost se ověří přechodnou sondou `DeleteOnClose` v existující složce a zápisovým handle na existující soubor. Nic se nevytvoří ani nezmění.
     - Vrací velikost kopie: `Required(DB)`, respektive bajty workspace, pro chybějící úložiště 0.
   - **`CreateRecoveryCopy`:**
     - Katalog jde přes `CatalogCopy.Write`.
     - Workspace se kopíruje jako přesné bajty přečtené přes `XmlFeedExplorerBackup.OpenExisting` s limitem 512 KiB. Zápis zajišťuje sdílený `RecoveryCopyFile.Write` (`CreateNew`, `WriteThrough`, `Flush(true)`), který nově používá i `DocumentRestoreTarget`.
     - Chybějící workspace se nekopíruje a nevznikne (`XmlRestoreWorkspaceMissing`). Koordinátor u chybějícího originálu kopii vůbec nežádá.
   - **`VerifyRecoveryCopy`:**
     - Katalog porovná celý stamp kopie, tedy schéma, pořadové číslo a operaci značky a obsah, s původní revizí z náhledu. Workspace porovná revizi přesných bajtů.
     - Neshoda skončí `XmlRecoveryCopyRevision`, kopie bez originálu `XmlRecoveryCopyWithoutOriginal`.
   - `ExpectedRevision`, `Apply` a `RestoreOriginal` dál odmítají (`XmlRestoreApplicationPending`). Běh koordinátoru proto pro XML skončí po kopiích této výjimkou.
5. **Kapacitní preflight koordinátoru.** `RestoreCoordinator.CheckCapacity` sčítá požadavky po fyzických svazcích dřív, než vznikne staging:
   - **Úložiště obnovy:** 2 MiB na žurnál a pro každý krok `Preflight` (velikost kopie).
   - **Datové svazky** přes `IRestoreCapacity.DataDemands`:
     - katalog: 2 × (konfigurace + kandidát) na WAL starých a nových stránek včetně indexů, kandidát na dočasné soubory, 1 MiB na nový katalog a rezerva 16 MiB;
     - workspace: stávající bajty + 2 × kandidát na dočasný a publikovaný soubor a rezerva 1 MiB.
   - **Identifikace svazku:** `RestoreVolumes.Of` použije nejbližší existující předek cesty a GUID svazku, takže připojený adresář je samostatný svazek. Volné místo se zjišťuje s ohledem na kvóty.
   - Požadavky na stejném svazku se sčítají, oddělené svazky se posuzují zvlášť.
   - **Přetečení a neplatné odhady:** sčítání probíhá `checked` a přetečení skončí `IOException`. Záporný odhad skončí `InvalidDataException`.
   - **Hlášení nedostatku místa:** úložiště obnovy hlásí „Nedostatek místa pro bezpečnostní bod návratu.“, datový svazek „Nedostatek místa na datovém svazku pro obnovu.“.
   - Kopie katalogu kontroluje místo ještě jednou těsně před zápisem (`CatalogCopyCapacity`).
   - Čítač značky chrání podmíněný `UPDATE … WHERE sequence < long.MaxValue`. Odmítnutý zápis skončí `CatalogMarkerExhausted` a vrátí se celá transakce. Stejně odmítá i `Preflight` a `ExpectedCatalog`.
6. **Vazba na operaci a pořadí zámků.**
   - **Pořadí zámků:** `Apply` drží výhradní bránu, ověří originály a teprve pak připravuje kopie. Kopie otevírají SQLite jen pro čtení a nezískávají bránu ani koordinační zámky modulu. Pořadí brána → úložiště z D4.1 tedy platí. Koordinační zámky XML a vypuštění práce zapojí D5.
   - **Kroky přípravy:** každý krok ve `staging-{operace}` má tento průběh:
     1. `RequireRevision`;
     2. kopie `original-NNN.bin`;
     3. flush;
     4. `VerifyRecoveryCopy` proti `Preview.Original`;
     5. SHA-256 kopie do žurnálu operace.
   - **Kontroly po kopiích:** `CheckOriginals` zachytí změnu originálu po kopii. `VerifyCopies` před přesunem do `pending`, před aplikací a před rollbackem zachytí změnu kopie po ověření.
   - **Selhání přípravy:** když příprava selže, vlastní staging procesu se smaže. Nevznikl z něj důkaz a aktivní data se nezměnila. Staging po ukončeném procesu zůstává k review.
   - **Zjištění testů:** zápis do studeného katalogu během kopie se kvůli sdílenému handle otevře jen pro čtení a selže (`SQLITE_READONLY`). Přitom vytvoří postranní soubory WAL, takže kopie odmítne sama sebe (`CatalogBusy`). Smíšený stav nevznikne.
7. **Oddělení od přenosných záloh.**
   - Kopie obnovy leží v soukromém kořeni brány (`staging-*`, `pending`, `completed-*`) se zúženými ACL podle SPB-05. Mají názvy `original-NNN.bin`.
   - Migrační kopie mají názvy `feed.v*.db` s manifestem účelu `migration`.
   - Ani jedna kopie není obálkou `BackupEngine`, takže ji validace přenosné zálohy odmítne. Žádná se nezapisuje do cílů záloh.
8. **Životní cyklus a úklid.** `RecoveryArtifacts.Inspect` a `CatalogCopy.Inventory` jen čtou. `RecoveryArtifacts.Cleanup` a `CatalogCopy.Cleanup` vracejí pravidlo úklidu, nic nemažou.

| Stav | Rozpoznání | Pravidlo úklidu |
|---|---|---|
| Migrační připravená | `feed.v*.db` s manifestem, shoda velikosti a SHA-256 (`deep` i `Inspect`) | `Retention` |
| Migrační neúplná po pádu | `feed.v*.db` bez manifestu | `Review` |
| Migrační poškozená nebo neověřitelná | neshoda s manifestem, nečitelný manifest | `Never` |
| Aktivní | `pending` nebo `active` | `Never` |
| Blokovaná | `pending` se žurnálem ve stavu `Blocked` (nový druh `Blocked`) | `Never` |
| Dokončená a ověřená | `completed-{id}` se žurnálem `Committed` nebo `RolledBack` a kopiemi shodnými s otiskem v žurnálu | `Retention` |
| Neúplná po pádu | `staging-{id}` bez `pending` | `Review` |
| Poškozená, neověřitelná nebo cizí | jakákoli jiná položka, `completed` s neshodou, staging vedle `pending` | `Never` |

   **Návrh retence k review (neimplementováno):**
   - Ponechat posledních 5 dokončených operací. Nikdy neodstranit tu nejnovější a odstraňovat jen staré položky `Retention`, a to až po schválení limitu.
   - Z migračních kopií ponechat 2 nejnovější připravené. Kopii poslední migrace odstranit nejdřív po úspěšné kvalifikaci verze, která ji vytvořila.
   - `Review` mazat jen výslovnou volbou uživatele, `Never` nikdy.
   - Adresář migračních kopií navrhuji umístit pod soukromý kořen obnovy (`Recovery/catalog-migration`), aby zdědil zúžená ACL. Určí se při aktivaci migrace.
9. **Testovací infrastruktura.**
   - Knihovna `RadimHub.Restore` zpřístupňuje interní API i `RadimHub.Tests` (`InternalsVisibleTo`), aby šlo podvrhnout svazky koordinátoru.
   - Povolený výčet statického auditu D4.2 se změnil:
     - Relace: místo jedné relace v `CatalogMarker.cs` uvádí dvě v `CatalogCopy.cs`. Obě jsou jen pro čtení, jedna ověřuje kopii a druhá čte stav pro preflight.
     - Přímé spojení: jediné přímé `SqliteConnection` se přesunulo z `CatalogMarker.cs` do `CatalogCopy.cs`. Otevírá zdroj jen pro čtení a nový soubor kopie, katalog jím nikdy nezapisuje.
   - Kontrola D3.6 `Stale` nově očekává, že `Preflight` prázdného kandidáta odmítne formátem plánu místo `XmlRestoreApplicationPending`.

#### Schválená rozhodnutí po D4.3

Uživatel 4. 12. 2026 schválil a uzavřel D4.3 na `731a514`:

- Migrační kopie katalogu budou v `Recovery/catalog-migration/`.
- Výchozí retence: 5 dokončených ověřených obnov a 2 ověřené migrační kopie.
- Aktivní, blokované, připnuté a neověřitelné kopie se automaticky nemažou.
- Retence se zatím neaktivuje.
- `artifacts/d43-run1.log` a prázdný `artifacts/d43-restore/` se smazaly. Ostatní diagnostické logy zůstávají do kvalifikace.

#### Schválený rozsah SPB-07D.4.4

Výchozí commit je `731a514` na větvi `feature/settings-profiles-backup`. Etapa přechází od plánování a ochranných kopií ke skutečné aplikaci obnovy katalogu.

1. **Validace potvrzeného kandidáta.**
   - Navazuje na `XmlRestorePlanDocument` a plánovací infrastrukturu D3.
   - Přísná kontrola formátu, verze, typu cíle, limitů, povinných členů a duplicitních i neznámých vlastností.
   - Odmítnutí blokovaného nebo neúplného kandidáta.
   - Opětovné ověření původní revize pod bránou.
   - Ověření živého místního stavu a relevantních historických závislostí.
   - Ověření skutečné identity cest včetně přesměrování, junctions a mapovaných jednotek. Nedostupný nebo neověřený zdroj zůstává pozastavený a automaticky se neaktivuje.
2. **Transakční aplikace katalogu.**
   - Katalogová část `XmlRestoreTarget.Apply` a `ExpectedRevision`.
   - Jedna SQLite transakce pro celý potvrzený výsledek katalogu.
   - Pořadí zámků podle D4.1.
   - Přesně zachované identity, pořadí a reference kandidáta. Žádné nové doménové rozhodování mimo potvrzený plán.
   - Transakční značka s ID operace ve stejné transakci.
   - Ověření výsledné projekce a referenční integrity před COMMIT.
   - `ExpectedRevision` vychází z očekávaného skutečného místního výsledku, ne jen z přenosné projekce nebo ze značky.
   - Běžné zápisy používají schválený společný commit. Případní další účastníci globální brány zohlední celý audit D4.1.
3. **Nepřenosná místní data.**
   - Zůstávají jen oprávnění a evidence, jejichž platnost je prokazatelná v nezměněném místním kontextu.
   - Nové, změněné a zkopírované zdroje nepřebírají cizí tajné údaje, nepotvrzená síťová oprávnění ani neplatné validátory. Čekají na místní doplnění a schválení.
   - Autorské revize zůstávají neměnné. Historické významy sémantických polí se nepřepisují.
4. **Trvalý stav pozastavení.**
   - `Requirements` kandidáta se stanou skutečným místním stavem:
     - pozastavené feedy a politiky;
     - zdroje čekající na doplnění;
     - revize čekající na potvrzení;
     - evidence čekající na ověření.
   - Pozastavení přežije restart.
   - Žádná automatická akvizice, fallback, indexace, aktivace politiky ani retence ho nesmí obejít.
5. **Ochrana historie a generací.**
   - Aplikují se `Removals` a `Protections` kandidáta. Odstranění položek s chráněnými historickými závislostmi se odmítne.
   - Dotčené generace se zneplatní pro nové použití, ale jejich historická data zůstanou. Chrání se sdílená těla generací i potřebné snapshoty.
   - Ochrana se ukládá trvale a je součástí revize katalogu.
   - Retenční a údržbové cesty ochranu respektují.
   - Během obnovy neproběhne fyzické mazání snapshotů, čištění historie ani automatická indexace.
   - Uvolnění ochrany bude později výslovná místní operace uživatele.
6. **Původně chybějící katalog.**
   - Nový katalog vznikne mimo aktivní cestu: úplné schéma v15 a aplikace kandidáta.
   - Kontroluje se integrita, cizí klíče, revize a značka. Následuje trvalý flush a bezpečná publikace bez přepsání existujícího souboru.
   - Souběžné vytvoření katalogu jiným procesem se odmítne.
   - Původně chybějící katalog s kandidátem `absent` zůstane chybějící.
7. **Ověření.**
   - Cílené testy:
     - Merge a Replace nad skutečným v15;
     - vytvoření chybějícího katalogu;
     - neměnnost autorských revizí;
     - místní oprávnění jen v nezměněném kontextu;
     - pozastavení importovaných zdrojů a politik;
     - ochrana generací a snapshotů i při následné údržbě;
     - změna místního stavu po potvrzení;
     - neplatný a pozměněný kandidát;
     - selhání před COMMIT;
     - skutečný pád procesu před COMMIT a po něm;
     - shoda `ExpectedRevision` se skutečnou revizí;
     - odmítnutí souběžné publikace.
   - Následuje Release build a relevantní regrese katalogu, indexace, retence, XML obnovy a exportu.
8. **Hranice.**
   - Workspace patří do D4.5. Rollback aktivních dat a úplné zotavení koordinátoru patří do D4.6.
   - Produkční registrace ani aktivace migrace v15 se neprovádí. Nové persistentní struktury ochrany patří do dosud nevydaného schématu v15.
   - Při nepřehledném rozsahu se rozdělení navrhne před rozsáhlou implementací.
   - Po dokončení se aktualizuje dokumentace a stav předání. Následuje commit a push do pracovní větve. D4.5 začne po společném review.
   - `main`, verze komponent a `artifacts/current/` se nemění.

#### Návrh rozdělení SPB-07D.4.4 k review

D4.4 zasahuje do schématu v15 a do plánovače, akvizice, indexace, retence a mazání snapshotů a generací. Patří do ní také nová kontrola identity cest přes handle (podle tabulky D4.1 původně D4.5), aplikace a vytvoření nového katalogu. V jednom review by to bylo nepřehledné. Navrhuji čtyři bloky, každý se samostatným commitem, pushem a review. Až do D4.4.3 nic nezapisuje obnovu.

| Blok | Obsah | Akceptační kritéria |
|---|---|---|
| **D4.4.1** Trvalý místní stav v15 a jeho respektování | Nové tabulky nevydaného v15: pozastavení (druh, položka, operace) a ochrana generací (generace, operace, důvody). Vznikají při migraci i inicializaci v15 a patří do revize a obsahového otisku. Prázdné tabulky otisk nemění, takže v14 a v15 se stejným obsahem ho mají shodný. Zábrany v plánovači, automatických aktualizacích, akvizici a fallbacku, aktivaci a stavbě indexu a v retenci generací. Dále v mazání snapshotů a těl (`UnusedBodies`), feedu a generace. Interní API pro zápis stavu použije zatím jen test. Uvolnění zůstává pozdější místní operací. | Každý řádek pozastavení zastaví každou automatickou cestu a přežije znovuotevření. Údržba nesmaže chráněnou generaci, její sdílená těla ani snapshoty. Zneplatněná generace se nepoužije pro aktivaci ani reuse. Audit D4.2 a značka pokryjí nové zápisy. Regrese katalogu, indexace, retence a aktualizací. |
| **D4.4.2** Přísná validace kandidáta a živého kontextu | Přísný čtenář dokumentu plánu: formát, verze, cíl, limity, povinné členy, duplicitní a neznámé vlastnosti, blokovaný nebo neúplný kandidát. Pod bránou opětovné ověření `Original`, `XmlBackupValidation` a `XmlRestoreFinal.Verify` nad živým snímkem včetně historických závislostí. Identita cest přes handle (`GetFinalPathNameByHandle`, sériové číslo svazku, ID souboru) proti chráněným kořenům. Rozpoznává junction, symbolický odkaz, mapovanou jednotku a UNC na tento počítač. Neověřitelný zdroj zůstane pozastavený. Jen čte. | Každý druh neplatného nebo pozměněného kandidáta se odmítne s přesným důvodem. Změna místního stavu po potvrzení se odmítne. Junction, mapovaná jednotka i UNC do chráněného úložiště se odmítnou. Nedostupná cesta skončí pozastavením, ne aktivací. |
| **D4.4.3** Transakční aplikace do existujícího v15 | `Apply` zapíše v jediné transakci `Use(operationId)`: kandidáta s přesnými identitami, pořadím a referencemi, `SourceOrders`, `Removals` (s odmítnutím chráněných závislostí), `Protections` a `Requirements` jako stav D4.4.1, pravidla nepřenosných dat a značku. Před COMMIT ověří projekci, FK a otisk. `ExpectedRevision` provede tutéž aplikaci ve zkušební transakci pod bránou, spočte otisk a transakci vrátí (rozhodnutí 1). | Merge a Replace nad skutečným v15. Neměnnost revizí a historických významů polí. Oprávnění jen v nezměněném kontextu. Pozastavení importovaných zdrojů a politik. Ochrana i po následné údržbě. Selhání před COMMIT a skutečný pád procesu před a po COMMIT. `ExpectedRevision` se rovná skutečné revizi. |
| **D4.4.4** Původně chybějící katalog a uzavření D4.4 | Nový katalog v15 ve staging složce modulu, aplikace kandidáta stejným kódem, integrita, FK, revize, značka, flush. Publikace bez přepsání (výhradní rezervace cílového názvu a přesun bez nahrazení). Souběžné vytvoření jiným procesem se odmítne. Kandidát `absent` nechá katalog chybět. Závěrečné regrese D4.4 a dokumentace. | Vytvoření chybějícího katalogu a pád před publikací a po ní. Odmítnutí souběžné publikace. `absent` nic nevytvoří. Regrese katalogu, indexace, retence, XML obnovy a exportu. |

**Rozhodnutí k potvrzení:**

1. **`ExpectedRevision` zkušební transakcí.**
   - Koordinátor volá `ExpectedRevision` pod bránou po vytvoření kopie. Cíl provede stejnou aplikaci v `BEGIN IMMEDIATE`, přečte výslednou projekci a otisk a transakci vrátí.
   - Výsledek je tak skutečný místní výsledek ze stejného kódu, nikoli druhý model. Aplikace proto musí být deterministická: žádný aktuální čas ani náhodné ID v hashované projekci, jen hodnoty z kandidáta, živého stavu a `operationId`.
   - Cenou je dvojí zápis do WAL. Odhad kapacity D4.3 s ním už počítá (2 × konfigurace + kandidát).
   - `Apply` pak před COMMIT ověří, že otisk odpovídá `ExpectedRevision`.
2. **Nové struktury jako součást nevydaného v15.**
   - Tabulky pozastavení a ochrany přibudou do definice v15 a migrace D4.2 je vytvoří ve stejné transakci jako značku.
   - Pevná kontrola definice značky (`DamagedCatalog`) se rozšíří i na ně.
3. **Význam požadavků.**
   - `SourceCompletion` zastaví celý feed bez fallbacku na jiný zdroj (podle kontraktu D3) a nastaví `ApprovalRequired`.
   - `PolicyActivation` pozastaví politiku: žádné sledování, interval, start, fallback, indexace ani retence.
   - `RevisionConfirmation` použije stávající `Confirmed = null`.
   - `FeedEvidence` a `EvidenceVerification` jsou řádky pozastavení. Evidence ani potvrzení se nemažou, ale do místního ověření se nepoužijí.
4. **Identita cest v D4.4.2 místo D4.5.** D4.5 tak zůstane jen workspace a ukládání přes `DocumentFile`.
5. **Uvolnění pozastavení a ochrany.** Zatím jen interní API pro testy. Uživatelskou operaci doplní D5 nebo SPB-07E.

#### Schválená rozhodnutí k D4.4 a zadání SPB-07D.4.4.1

Uživatel schválil rozdělení D4.4 na bloky D4.4.1–D4.4.4 podle návrhu v `3b299f9` a potvrdil rozhodnutí 1–5 s těmito upřesněními:

1. **`ExpectedRevision` zkušební transakcí.** Zkušební i skutečná transakce používají tentýž aplikační kód. Platí:
   - aplikace je absolutně deterministická;
   - mimo SQLite nemá nevratné vedlejší účinky;
   - během zkoušky se nemění trezor, soubory, snapshoty, workery ani plánovač;
   - rollback je úplný včetně značky;
   - očekávaný otisk je vázaný na operaci a potvrzeného kandidáta;
   - před skutečným COMMIT se otisk ověří;
   - kapacitu a výkon dvojí aplikace ověří D4.7.
2. **Tabulky pozastavení a ochrany patří do nevydaného v15.** Prázdné struktury nemění obsahový otisk proti ekvivalentnímu v14. Neúplné nebo neplatné schéma v15 se odmítne.
3. **Význam všech požadavků je schválený.**
   - `SourceCompletion` zastaví celý feed bez fallbacku.
   - `FeedEvidence` a `EvidenceVerification` zachovají historické důkazy, ale nedovolí jejich použití jako aktuálně platného potvrzení.
4. **Identita cest patří do D4.4.2.** D4.5 zůstává zaměřená na workspace.
5. **Interní API pro uvolnění pozastavení a ochrany je schválené.** Produkční uživatelská operace přijde v D5 nebo SPB-07E. Ochrana se nikdy neuvolňuje automaticky.

**Zadání D4.4.1 (GO):**

- Rozsah: výhradně trvalý místní stav a jeho respektování podle návrhu.
- Zvláštní pozornost:
  - úplnost všech automatických i údržbových cest;
  - kontroly nejen při zařazení, ale i před publikací výsledku;
  - běžící úloha, která narazí na nově vzniklé pozastavení;
  - sdílená těla generací a snapshoty;
  - historický přístup ke zneplatněným generacím zůstává, ale nesmí se znovu aktivovat ani použít;
  - více současných důvodů ochrany, kdy uvolnění jednoho neodstraní ostatní;
  - zahrnutí nového místního stavu do revize a ochranných kopií;
  - aktualizace auditu zapisujících transakcí.
- Testy: cílené testy každé zábrany a trvalosti po restartu a relevantní regrese aktualizací, akvizice, indexace, historie, retence a exportu.
- Skutečná aplikace obnovy se zatím neimplementuje.
- Po dokončení: aktualizace dokumentace a Stavu předání, samostatný commit „SPB-07D.4.4.1“ a push do `feature/settings-profiles-backup` (schváleno). D4.4.2 začne po společném review. Main, verze komponent a `artifacts/current` se nemění.

#### Stav SPB-07D.4.4.1 při přerušení 4. 12. 2026

Práci přerušil uživatel kvůli předání druhému agentovi. Změny nejsou commitnuté. Release build celého řešení `RadimHub.slnx` v uzamčeném režimu prošel bez chyb a varování. **Nic z níže uvedeného zatím nebylo otestováno.**

**Hotové v kódu (`src/RadimHub.XmlFeeds`):**

- **`CatalogMarker.cs`:**
  - tabulky `RestoreSuspensions(kind, item, operation)` a `GenerationProtections(generation → FeedGenerations(id), reason, operation)`, obě `WITHOUT ROWID` s primárním klíčem přes všechny sloupce, takže stejná položka může mít více druhů a operací;
  - `CreateMarker` je vytváří při migraci i inicializaci v15;
  - `ReadMarker` vyžaduje přesnou SQL definici všech tří tabulek a odmítne index nebo trigger nad nimi (`DamagedCatalog`);
  - `ReadContent` doplní `Local`;
  - `ContentHash` zahrne `Local` jen tehdy, když není prázdný, aby měl prázdný v15 stejný otisk jako v14.
- **`CatalogBackupRead.cs`:** vlastnost `CatalogConfigurationSnapshot.Local`. `ReadBackupSnapshot` s historií ji naplní.
- **`Catalog.cs`:** `Session.Schema` (schéma načtené na začátku transakce).
- **Nový `CatalogRestoreState.cs`:**
  - výčty `RestoreSuspensionKind` a `GenerationProtectionReason`, záznamy `RestoreSuspension`, `GenerationProtection` a `CatalogLocalState`;
  - SQL `SuspendedFeedsSql`: feed je pozastavený, pokud se pozastavení týká jeho samotného, jeho zdroje nebo revize jeho mapovacího profilu (fail-closed);
  - SQL `ProtectedGenerationsSql`: chráněné generace a jejich původy z `GenerationOrigins`, určené pro údržbu;
  - pomocné funkce `NotProtected` a `NotSuspended`, které na v14 vracejí `"1"`;
  - kontroly `IsSuspended`, `IsProtected` (jen přímá ochrana, pro aktivaci a reuse), `HasSuspension` a `RequireActive` (`RestoreSuspended`);
  - `ReadLocalState` v pevném pořadí s limitem 100 000 řádků;
  - zápis `WriteLocalState(s, operation, …)` v transakci identifikované operace. Ověřuje existenci položky; chránit lze jen generaci ve stavu Ready, Active nebo Retired. Používá ho `AddLocalState(operation, …)`;
  - uvolnění `ReleaseSuspension` a `ReleaseProtection` smaže právě jeden řádek, jinak hlásí `RestoreStateMissing`.
- **Zábrany:**
  - `UpdateScheduler.Refresh`: pozastavený feed nedostane watcher, interval ani start při otevření;
  - `UpdateRunner.Run`: odmítne každou operaci pozastaveného feedu (`RestoreSuspended`, pokus se zapíše jako Failed). Chráněná aktivní generace není `compatible` ani `same`, takže nevznikne Unchanged ani inkrementální stavba;
  - `FeedAcquirer.Acquire`: kontrola po `Enabled` a před zápisem `Running`. `Reason` převede `RestoreSuspended`;
  - `Catalog.Success` (publikace akvizice) a `UpdatePolicy.Finish` (publikace výsledku aktualizace, také přijetí review): `RequireActive` v transakci, která pokrývá běžící úlohu s nově vzniklým pozastavením;
  - `IndexCatalog.Activate`: `RequireActive` a odmítnutí přímo chráněné generace (`GenerationProtected`);
  - `FeedIndex.Build`:
    - kontrola na začátku;
    - chráněný základ reuse → `BaseChanged`;
    - v transakci přechodu do Ready znovu `RequireActive` a kontrola, že základ mezitím nezískal ochranu;
  - `RemoveRegistration` (`RemoveFeed` i `LibraryCatalog.RemoveRegistration`): `RequireActive`;
  - `Save`: odebrání zdroje s pozastavením → `RestoreSuspended`. Úprava pozastaveného feedu zůstává povolená, protože jí se zdroj místně doplňuje;
  - `DiscardEditorDraft`: revize s pozastavením → `RestoreSuspended`;
  - `UpdateDiagnostics.SafeCode`: `RestoreSuspended` a `GenerationProtected`. UI zatím použije obecný text.

**Zbývalo při předání:**

1. **`IndexMaintenance.MaintainAsync`:**
   - kandidáti retence vynechají `NotProtected(s,"r.g")` a pozastavený feed;
   - konstantu `protectedHash` je potřeba převést na funkci podle schématu relace. Na v15 doplní hashe generací z `ProtectedGenerationsSql` a akvizic pozastavených feedů, a to i v transakci `UPDATE SnapshotFiles … 'Deleting'`;
   - pozor: `UpdateScheduler.OpenAsync` volá `MaintainAsync` pro všechny feedy, takže pozastavený feed musí údržba přeskočit, ne vyhodit výjimku.
2. **`DeleteGenerationUnderLock`:** dotaz vynechá `NotProtected(s,"f.g")` a `NotSuspended(s,"f.feed")` (`GenerationInUseOrMissing`, UI už hlásí „chráněná“).
3. **`ClearIndexRows` a `RecoverIndexUnderLock`:** obranné odmítnutí chráněné generace v `ClearIndexRows`. Zotavení chráněnou generaci přeskočí, aby smyčka zotavení neuvízla.
4. **Volitelně `EnqueueJobs`:** pro `Automatic` vyřadit pozastavené feedy. Běh je odmítne i bez toho.
5. **`CheckBackupReadBudget`:** rozhodnout, zda zahrnout nové tabulky jen pro v15. `Policy.Check` vyžaduje existenci tabulky, takže nepodmíněné zahrnutí by rozbilo v14. `ReadLocalState` má zatím vlastní limit.
6. **Ochranné kopie:** ověřit testem, že `CatalogCopy.Identify` a `Inspect` počítají otisk přes `ReadContent`, takže místní stav je součástí revize kopie.
7. **Audit zapisujících transakcí (D4.2):** doplnit `AddLocalState`, `ReleaseSuspension` a `ReleaseProtection` a případně upravit počty v kontrole `d42`.
8. **Testy:** nová kontrola `d441` v `tests/RadimHub.XmlFeeds.Tests` (např. `CatalogRestoreStateChecks.cs`, registrace v `Program.cs`):
   - **schéma a otisk:** vznik tabulek při nové v15 i migraci a odmítnutí neúplného nebo pozměněného v15 (konstruktor, `Verify`, `ReadBackupSnapshot`). Shodný otisk v14/v15 při prázdném stavu a změna otisku při neprázdném;
   - **značka, kopie a trvalost:** značka s operací, místní stav v kopiích a trvalost po znovuotevření;
   - **zábrany:** každá zábrana z výčtu výše, včetně běžící aktualizace, která narazí na nové pozastavení přes callback průběhu;
   - **údržba:** zachování chráněných generací, sdílených těl původů a snapshotů;
   - **API:** více důvodů a operací, kdy uvolnění jednoho ponechá ostatní, a validace zápisu (neexistující položka nebo generace, v14);
   - **mutace:** mutační kontroly zábran.
9. **Regrese:**
   - `d42`, `c1`, `updates`, `index`, `check` (známá selhání falešného workeru v prostředí), `d1` a historie;
   - `RadimHub.Tests --settings-xml-restore` (test `MarkerRevision` ověřuje shodu otisku v14/v15) a `--settings-xml-export`.
10. **Dokumentace a předání:** sekce „Ověření“ a „Známá omezení“ D4.4.1, potom commit „SPB-07D.4.4.1“ a push.

**Návrhová rozhodnutí k ověření při review:**

- **Fail-closed:** jakékoli pozastavení související s feedem zastaví veškerou automatickou i odvozenou práci feedu a publikaci jejích výsledků. Ruční aktualizace se také odmítne.
- **Původy chráněné generace:** retence je nemaže, ale aktivaci ani reuse neblokují.
- **Zápis outcome při odmítnutí:** když `Success` odmítne publikaci, akvizice zapíše do `Feeds.outcome` výsledek pokusu `RestoreSuspended`. Mění se jen záznam pokusu, nikoli důkaz.
- **Validátory zdroje:** úprava konfigurace zdroje pozastaveného feedu je dál maže stávajícím způsobem. Pokud má `FeedEvidence` validátory chránit i před uživatelskou úpravou, je to otevřený bod.
- **Známé omezení do D4.4.3:** aktivní zneplatněná generace zůstává čitelná pro historii a vyhledávání, dokud ji D4.4.3 nevyřadí.

#### Dokončení SPB-07D.4.4.1

- Plánovač vynechá pozastavené feedy při sestavení plánu i při zařazení automatické úlohy. Zápis stavu běžící akvizice, zahájení stavby a přechod generace do `Ready` ověřují pozastavení ve svých transakcích. Akvizice ověřuje pozastavení i před každým zdrojem ve fallbacku.
- Aktualizace ověřuje, že její generace smí sloužit jako provozní důkaz. Kontrola je součástí transakcí, které zapisují odvozenou historii, výsledek nebo aktivaci po review. Pozastavená úloha může zapsat diagnostiku neúspěšného pokusu. Historický přístup k chráněným generacím zůstává dostupný.
- Retence a ruční odstranění vynechají chráněné generace i generace, z nichž přebírají těla. Zotavení chráněný původ přeskočí i při rozpracovaném odstranění. `UnusedBodies` ponechá čekající položky chráněných původů k úklidu po uvolnění. Snapshoty chráněných generací, jejich původů a pozastavených akvizic se chrání i při sdílení s jiným feedem. Údržba kontroluje ochranu při výběru, zápisu `Deleting` a znovu pod zámkem zapisující transakce po ověření souboru.
- Audit D4.2 zahrnuje zápisy do obou tabulek. `AddLocalState` používá identifikovanou transakci `Use(operation, ...)`, `ReleaseSuspension` a `ReleaseProtection` používají běžnou zapisující transakci `Use`. Společný commit zapíše značku. Místní stav má samostatný souhrnný limit 100 000 řádků při čtení i zápisu. Rozpočet přenosné konfigurace se počítá stejně ve v14 a v15.
- Při ruční změně zdroje se zneplatní validátor svázaný s předchozí konfigurací. Pozastavení nadále brání akvizici a poslední katalogizovaná akvizice zůstává v historii. Při odebrání zdroje nebo konceptu rozhoduje kombinace druhu pozastavení a identity položky.

##### Ověření

- Nově naměřený uzamčený Release build celého `RadimHub.slnx` na Windows x64 prošel s 0 chybami a 0 varováními. Cílené sady ověřují změněné cesty katalogu, závislý XML modul a jeho adaptér zálohy.
- `d441` 6/6. Pokrývá inicializaci a migraci v15, odmítnutí poškozeného schématu, otisk, ochrannou kopii, trvalost, uvolnění jednotlivých záznamů, všechny druhy pozastavení, souběh při publikaci a zachování generací, sdílených těl i snapshotů. Čtyři mutace samostatně odstranily zábranu publikace výsledku, přechodu do `Ready`, úklidu `UnusedBodies` nebo poslední kontroly před odstraněním snapshotu. Každou zachytila příslušná kontrola v `d441`.
- `d42` 13/13, `c1` 5/5, `check` 8/8. Prošly také `updates`, `index`, `d1`, `f4`, `g32` a `g33`. Testy `index` a `check` běžely z testovacího sestavení s přibaleným .NET, aby jejich pomocné procesy našly runtime v izolovaném prostředí. První běh `check` dokončil všech osm kontrol a selhal při úklidu dočasného `memory.xml`. Opakovaný běh prošel i s úklidem.
- `RadimHub.Tests --settings-xml-export` 12/12 a `--settings-xml-restore` 62/62. Regrese byly měřené v této etapě. Upřesnění typové kontroly při odebrání zdroje a konceptu je cíleně pokryté ve finální sadě `d441`.
- Logy ověření jsou v `artifacts/spb-07d441/`. Přenos mezi počítači vyžaduje nové sestavení.

##### Známá omezení

- Zneplatněná aktivní generace zůstává čitelná ve vyhledávání a historii. Vyřazení aktivní generace ze současného stavu feedu provede až D4.4.3. Uvolnění ochrany nebo pozastavení přes uživatelské rozhraní patří do D5 nebo SPB-07E.
- Testování pokrývá datové a provozní změny XML modulu. Kompletní regrese RadimHubu zůstává součástí kvalifikace vydání. D4.4.1 je interní krok nevydaného schématu v15, takže samostatné vydání XML modulu není potřeba.

#### Schválené zadání SPB-07D.4.4.2 (4. 12. 2026)

D4.4.1 je schválený a uzavřený na `b20276d` ve větvi `feature/settings-profiles-backup`. Při ruční změně zdroje se zneplatní validátor původní konfigurace, historická akvizice se zachová. Pomocná sestavení D4.4.1 se ponechají.

- Přísně číst potvrzený dokument kandidáta podle formátu, verze, typu cíle, povinných členů, přesných typů a limitů. Odmítnout duplicitní a neznámé vlastnosti, blokované nebo neúplné plány a nesoulad `Requirements`, `Removals`, `Protections`, `SourceOrders` nebo přemapování cest. Použít stávající doménovou validaci D3.
- Pod bránou ověřit původní revize katalogu a workspace i úplnost potvrzeného výsledku proti živému stavu. Zkontrolovat reference, neměnnost autorských revizí, historii, požadavky na pozastavení, ochrany generací a zachování dříve uložených ochran a pozastavení bez osiřelých záznamů.
- Ověřit skutečnou identitu cest přes Windows handle, finální cestu a identitu svazku a souboru. Zohlednit junctiony, symbolické odkazy, mapované jednotky, místní UNC a chráněné kořeny RadimHubu a Rozcestníku. Nedostupný nebo neověřitelný zdroj se nesmí automaticky aktivovat. Síťové ověření musí být časově omezené a nesmí bez místního schválení předávat údaje vzdálenému serveru. Identitu znovu ověřit při pozdějším schválení a použití zdroje.
- Etapa pouze ověřuje a respektuje potvrzená rozhodnutí. Ověřit neplatné a pozměněné kandidáty, změny živých revizí a místního stavu, přesměrování cest a absenci zápisů. Dokončit uzamčený Release build, cílené testy a relevantní regrese.
- Uživatel schválil samostatný commit `SPB-07D.4.4.2` a push do stávající pracovní větve. D4.4.3 naváže po společném review. Main, verze komponent a `artifacts/current` se nemění.

##### Implementace D4.4.2

- `XmlRestorePlanDocument` čte potvrzený katalog a workspace do typovaných projekcí. Kontroluje členy, typy, limity, duplicitní klíče, chybějící projekci a příznak blokace. Přenosné části procházejí stávajícím kontraktem zálohy. Záznamy cest se porovnávají s potvrzenými pravidly, ručními volbami a mapou identit.
- `RestoreCoordinator.Validate` drží stávající `RestoreGate`. Ověří původní revize, registr cílů a otisky potvrzených kandidátů. XML validátor čte katalog a workspace společně a znovu použije doménovou validaci, graf a plánování požadavků a ochran z D3. Ověří závislosti odstranění, autorské revize, pořadí zdrojů, vlastníky dříve chráněných generací a existenci dříve pozastavených položek. Obě živé revize se ověří ještě po kontrole cest.
- Kontrola cest otevírá každý další segment relativně k ověřenému handle adresáře. Používá místní tabulku zařízení, finální cestu se svazkem a 128bitový identifikátor souboru. Junction nebo symbolický odkaz se zpracuje jako nový vstup do stejné kontroly. UNC na tento počítač se vyhodnotí pomocí místního disku nebo metadat místní služby sdílení s dvousekundovým rozpočtem. Vzdálené UNC, mapované jednotky a vzdálené cíle odkazů neotevírá. Přepsaný nebo nový zdroj dál vyžaduje místní doplnění a schválení. [NtCreateFile](https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntcreatefile) · [GetFinalPathNameByHandle](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfinalpathnamebyhandlea)
- Ověření identity je údaj z okamžiku kontroly. Pozdější operace místního schválení a skutečného otevření zdroje musí identitu ověřit znovu. Samotné ověření drží pouze bránu a čtecí handly, v katalogu ani workspace nevytváří data.

##### Ověření a omezení D4.4.2

- Uzamčený Release build celého řešení na Windows x64 prošel s 0 chybami a 0 varováními. Nová sada `RadimHub.Tests --settings-xml-live-validation` prošla 7/7 skupin. Ověřila neplatné kandidáty, vazbu jejich bajtů na potvrzení, změny katalogu a workspace, ochrany starších operací, přemapování cest a čtecí charakter ověření.
- Skutečný junction do chráněného úložiště a místní administrativní UNC se ověřily přes identitu téhož souboru. Kontrola mapované jednotky používala syntetický záznam tabulky zařízení a skutečný místní handle. Vytvoření skutečného symbolického odkazu vyžadovalo oprávnění Windows, proto se tato část testu přeskočila.
- Nově naměřené regrese prošly. `--settings-xml-restore` 62/62, `--settings-xml-export` 12/12, `--settings-integration` 11/11, cílené scénáře `RadimHub.Restore.Tests` 11/11, `d42` 13/13 a `d441` 6/6. Výběr zahrnuje vazbu potvrzení, společný plán komponenty, původní revize, zámky, kapacitu, bezpečnostní kopie a zotavení. Kompletní regrese RadimHubu zůstává součástí kvalifikace vydání.
- Rozsah regresí vychází ze změn validace sdíleného koordinátoru, XML adaptéru a read-only snímku katalogu. Logy jsou v `artifacts/spb-07d442/`. Při předání na jiný počítač se sestavení obnoví. Blok je součástí vývoje nevydané obnovy, takže samostatné vydání XML modulu ani společné knihovny není potřeba.

#### Schválené zadání SPB-07D.4.4.3 (4. 12. 2026)

D4.4.2 je schválený a uzavřený na `9fed597` ve větvi `feature/settings-profiles-backup`. Logy se zachovají. Skutečná mapovaná jednotka a symbolické odkazy patří do závěrečné kvalifikace.

- Aplikovat pouze potvrzený kandidát existujícího katalogu v15. Zkušební i skutečná transakce provedou stejný deterministický zápis s ověřením původní revize uvnitř transakce a v pořadí zámků D4.1.
- Zkušební transakce vypočte úplný očekávaný otisk a vrátí všechny zápisy včetně značky. Skutečná transakce před COMMIT porovnává výsledek se závaznou revizí předanou koordinátorem. Otisk je vázaný na původní revizi, kandidáta a ID operace. Náklady dvojí aplikace ověří D4.7.
- V jedné transakci zapsat výsledné identity, pořadí, reference, `SourceOrders`, `Removals`, `Requirements`, `Protections` a místní stav se značkou operace. Ověřit úplnost projekce a referenční integritu. Zachovat autorské revize, historické významy, akvizice a potřebné důkazy. Místní oprávnění zachovat pouze v prokazatelně stejném kontextu.
- Vyřadit zneplatněné aktivní generace z provozního stavu a ponechat je v historii. Ochrany původů, těl, snapshotů i dřívější místní stav musí přežít další obnovu a restart. Aplikační transakce pracuje pouze se SQLite.
- Ověřit Merge a Replace, odmítnutí konfliktů a odlišného očekávaného výsledku, úplný rollback zkoušky, determinismus, oprávnění a historii, stav a ochrany po restartu, selhání a skutečný pád procesu před COMMIT a po něm. Provést uzamčený Release build a relevantní regrese.
- Vytvoření chybějícího katalogu patří do D4.4.4, workspace do D4.5, rollback publikovaného výsledku do D4.6 a produkční zapojení do pozdější etapy. Uživatel schválil samostatný commit `SPB-07D.4.4.3` a push do stávající větve. D4.4.4 čeká na společné review. Main, verze komponent a `artifacts/current` se nemění.

##### Implementace D4.4.3

- Koordinátor získá bez čekání `updates.lock`, `acquisition.lock` a `index-writer.lock` před bránou. Předá původní revizi do zkoušky a do zápisu předá původní i očekávanou revizi ze žurnálu. Hash potvrzených bajtů kandidáta kontroluje při přípravě a těsně před aplikací.
- Jeden zápisový průchod na existujícím v15 WAL ověří původní revizi uvnitř `BEGIN IMMEDIATE`, použije validaci D4.4.2 a zapíše potvrzený výsledek. Po společném zápisu transakční značky ověří FK a přečte úplnou logickou projekci. Zkouška provede rollback. Skutečný zápis porovná čerstvě přečtenou revizi se závaznou očekávanou revizí před COMMIT.
- Zachovají se lokální zdroje, jejichž konfigurace a vlastnictví odpovídají potvrzenému výsledku. Nový nebo změněný zdroj čeká na místní schválení a ztratí příslušný validátor. Redigovaná adresa je prázdná jen u rozpracovaného zdroje se schvalovacím příznakem. Autorské revize a dřívější historické důkazy zůstávají pod původními ID.
- Zneplatněné `Active` a `Ready` generace přejdou do `Retired`. D4.4.1 chrání jejich řádky a sdílené původy. Tabulka `GenerationProtectedSnapshots` přidává přesné vazby pro potvrzené snapshoty, včetně poslední akvizice feedu s odlišným hashem. Vazba trvá po restartu a vyprší s uvolněním příslušného důvodu a operace. Pokud tabulka ve starším vývojovém katalogu v15 chybí, vznikne v první aplikační transakci, která potvrzené snapshoty ukládá.
- Nezměněný workspace může figurovat v potvrzení jako čtecí závislost. Pokud by se workspace měl změnit, příprava odmítne plán před publikací katalogu. Zkouška i samotný zápis mění pouze SQLite. Zotavení publikovaného výsledku zůstává součástí D4.6.

##### Ověření a omezení D4.4.3

- Uzamčený Release build celého řešení prošel s 0 chybami a 0 varováními. Nová sada `--settings-xml-catalog-apply` prošla 6/6 skupin. Ověřila obě varianty obnovy, odstranění a FK, zachování důkazů a oprávnění, odmítnutí použití rozpracovaného zdroje, trvalé pozastavení a ochranu po restartu, vyřazení aktivní generace, determinismus zkoušky a odmítnutí jiného výsledku před COMMIT.
- Skutečný proces se zastavil těsně před SQLite COMMIT a těsně po něm. Po jeho zabití a signalizovaném ukončení měl katalog přesně původní nebo připravenou očekávanou revizi ze žurnálu. Test zapsaný stav porovnal bez spuštění rollbacku publikovaného katalogu.
- Regrese prošly v knihovně obnovy (28/28), plánování a přípravě XML obnovy (62/62), validaci živého kontextu (7/7), XML exportu (12/12) a integraci nastavení (11/11). Prošly také katalogové sady `d42` (13/13) a `d441` (6/6) i sady `updates` a `check` pro provozní cesty XML. Rozsah pokrývá sdílený koordinátor, projekci a čtení katalogu, místní oprávnění, indexaci a retenci.
- První souběžný běh zachytil přechodné odmítnutí přejmenování přípravného adresáře ve Windows před skutečnou aplikační transakcí. Samostatný opakovaný běh prošel včetně injektované chyby před COMMIT. Logy jsou v `artifacts/spb-07d443/`.
- Náklady zkušebního zápisu a kvalifikace skutečné mapované jednotky a symbolických odkazů patří do závěrečného ověření. Blok je součástí nevydané obnovy XML modulu a koordinátoru. Samostatné vydání těchto komponent není potřeba.

#### Schválené zadání SPB-07D.4.4.4 (4. 12. 2026)

- Navázat na `c35f602` ve větvi `feature/settings-profiles-backup`. Před pokračováním ověřit převod `PolicyActivation` na vlastnící feed a sjednotit finální definici v15, aby chybějící tabulka ochranných vazeb nemohla být považována za prázdný stav.
- Chybějící katalog ponechat chybějící pro kandidáta `absent`. Jinak použít společnou aplikaci potvrzeného kandidáta, úplné schéma v15 a deterministický otisk se značkou operace.
- Nový katalog připravit ve stagingu na cílovém svazku. Ověřit integritu, FK, projekci a závazný otisk, propláchnout samostatný databázový soubor na disk a publikovat jej atomicky bez přepsání. Souběžně vytvořený katalog zachovat. Přerušený staging evidovat pro D4.6.
- Ověřit kapacitu, odmítnutí kandidáta, selhání a souběh publikace i skutečný pád procesu před publikací a po ní. Provést uzamčený Release build a závěrečné regrese D4.4. Přechodné odmítnutí přejmenování adresáře ve Windows evidovat pro D4.7 a uložené logy zachovat.
- Uživatel schválil commit a push do stávající větve. D4.5 čeká na společné review. Main, verze komponent a `artifacts/current` se nemění.

##### Review D4.4.3 a finální schéma v15

- `PolicyActivation` zapisuje do `RestoreSuspension.Item` vlastníka politiky `XmlIdentity.Owner`. U dnešního formátu se `Id` politiky rovná `Owner`, ale odvozené `ConflictId` má jinou hodnotu. Test ověřuje pozastavení pouze kvůli změně politiky a kontroluje uložené ID feedu po novém otevření.
- Jediná definice v15 vyžaduje `CatalogMarker`, `RestoreSuspensions`, `GenerationProtections` a `GenerationProtectedSnapshots`. Používá ji nová inicializace, upgrade v14 a ověření existujícího v15. Chybějící nebo změněná tabulka ochranných vazeb zastaví otevření, čtení místního stavu i mazání snapshotů. Předchozí vývojový katalog v15 bez tabulky vyžaduje novou testovací instanci nebo obnovu z prokazatelně úplné kopie. Prázdná náhradní tabulka nemůže rekonstruovat ztracené vazby. Toto je finální definice před prvním vydáním v15.

##### Implementace D4.4.4

- `absent` při chybějícím originálu zachová absenci a nic nevytváří v modulu. Pro obsahový kandidát založí zkouška schéma v15 v paměti, provede stejný zapisující průchod jako skutečná aplikace a vrátí transakci. Očekávaná revize nese sekvenci 2 a ID operace. Koordinátor ji uloží před skutečným zápisem do žurnálu.
- Skutečná aplikace zapíše `staging/catalog-restore/restore-catalog-<operationId>.db` pod datovým kořenem modulu. SQLite provede checkpoint, poslední připojení se uzavře, soubor se propláchne na disk a ověří se integrita, FK, samostatnost souboru a přesná revize ze žurnálu. Stav schématu a výsledná projekce se ověřují i uvnitř společného zápisového průchodu. [SQLite WAL](https://sqlite.org/wal.html)
- Ověřený soubor se znovu ověří SHA-256 na handle, který ho přejmenuje do `library/feed.db`. Přejmenování s `ReplaceIfExists=false` rezervuje cílový název a publikuje soubor jedinou operací. Závod s cizím vytvořením cíle skončí bez přepsání. Před opakováním kvůli krátkému zámku se znovu kontroluje absence cíle i sidecarů. [Microsoft FILE_RENAME_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_rename_info)
- Inventura stagingu přiřazuje běžné soubory a sidecary k ID operace z názvu. Jiné položky označí bez ID. Nález lze porovnat s žurnálem a ověřit jako samostatnou databázi, pokud zápis doběhl. Inventura nepřiděluje oprávnění k úklidu. Artefakty neúspěšné nebo přerušené aplikace zůstávají pro D4.6.

##### Ověření a omezení D4.4.4

- Uzamčený Release build celého řešení prošel s 0 chybami a 0 varováními. Sada `--settings-xml-catalog-apply` prošla 8/8 včetně obou kontrol z review. Sada `--settings-xml-catalog-publish` prošla 6/6. Zahrnuje absent, Merge a Replace, determinismus, neplatného kandidáta, odlišnou očekávanou revizi, simulovaný nedostatek místa, selhání publikace a závod o cílový název s cizím katalogem.
- Skutečné zabití procesu těsně před přejmenováním ponechalo živý katalog chybějící a staging šel ověřit proti žurnálu. Po zabití těsně po přejmenování měl živý katalog přesnou připravenou revizi a fungoval jako samostatný soubor.
- Závěrečné regrese prošly v plánování a přípravě XML obnovy (62/62), validaci živého kontextu (7/7), XML exportu (12/12), sdíleném koordinátoru obnovy (28/28) a integraci nastavení (11/11). Prošly katalogové sady `d42` (13/13), `d441` (6/6), `updates` (4/4) a `check` (8/8). Rozsah pokrývá otevření katalogu, migraci, aplikaci přes koordinátor a provozní čtení, indexaci a retenci. Dílčí test skutečného symbolického odkazu vyžaduje oprávnění Windows a byl přeskočen.
- Pro D4.7 zůstává dříve zaznamenané přechodné odmítnutí přejmenování přípravného adresáře ve Windows a měření dvojí aplikace. Skutečná mapovaná jednotka a symbolické odkazy čekají na závěrečnou kvalifikaci. Logy D4.4.4 jsou v `artifacts/spb-07d444/`. Při předání na jiný počítač se sestavení obnoví.
- Obnova workspace patří do D4.5, zotavení publikovaných katalogů a práce se stagingem do D4.6. Produkční obnova zůstává vypnutá. Jde o vývoj nevydaného schématu a interního adaptéru, XML modul ani knihovna XML katalogu samostatné vydání nepotřebují.

#### Schválené zadání SPB-07D.4.5 (4. 12. 2026)

- Navázat na `6cd864f` ve větvi `feature/settings-profiles-backup`. Uživatel schválil D4.4.3 a D4.4.4 a uzavřel D4.4.
- Použít `DocumentFile`, `RestoreCoordinator` a ochranné kopie D4.3. Odvodit přesné bajty a očekávanou revizi z potvrzené projekce a originálu. Porovnat původní revizi před zápisem a závaznou revizi před atomickou publikací.
- Pro Merge a Replace zachovat identity, pořadí, přemapování a potvrzené resety. Odvodit `WorkingFeed` z výsledného katalogu. Platná místní oprávnění zachovat pouze ve stejném kontextu. Importovaný veřejný HTTP zůstane nepotvrzený.
- Zachovat absenci, prázdné hodnoty, při shodě přesné původní bajty a čtení dosavadních schémat. První publikace odmítne přepsat mezitím vzniklý soubor.
- Aplikovat katalog před workspace a ověřit reference proti skutečně aplikovanému katalogu. Při selhání druhého cíle zachovat žurnál a kopie pro D4.6.
- Ověřit uzamčený Release build, cílené scénáře včetně skutečných pádů procesu kolem publikace a nezbytné regrese. Schválený samostatný commit `SPB-07D.4.5` odeslat do pracovní větve. Produkční aktivace, main, verze a `artifacts/current/` jsou mimo zadání. D4.6 čeká na společné review.

##### Implementace D4.5

- `ExpectedRevision` odvodí bajty ze stejného převodu jako `Apply` a vrátí jejich SHA-256 ve stávající revizi workspace. Chybějící výsledek má revizi `Missing`. Při shodě uloženého významu a názvu pracovního feedu se použije revize originálu a soubor zůstane bajtově nedotčený. U pracovního feedu se uloží přesný název potvrzený ve výsledku katalogu.
- Převod zapisuje schémata 1 i 2 ve formátu čteném editorem. Zachovává pořadí seznamů, identity, přemapování, neutrální resety i rozdíl mezi chybějící a prázdnou knihovnou. Pokud projekce obsahuje knihovnu bez rozložení, uložený formát ji vloží do výchozího rozložení a objektu analytiky. Limit 512 KiB se ověří nad skutečně zapisovanými bajty.
- Schválení HTTP zůstane místnímu obrazovému profilu se stejnou identitou a stejným nastavením, pokud ho projekce neoznačila k novému schválení. Nové, kopírované a převzaté schválení se zapíše jako vypnuté. Lokální stav zdrojů katalogu se nadále řídí pravidly D4.4.
- Koordinátor používá stávající pořadí katalog → workspace a ověřené kopie D4.3. Workspace se v přípravě odvozuje z projekce. Při aplikaci znovu ověří reference a název pracovního feedu proti skutečnému katalogu po jeho aplikaci. Revizi každého cíle lze přečíst samostatně pro žurnál a zotavení.
- Běžný zápis `ExplorerSettings.Save` i obnova používají tentýž `DocumentFile` a jeho výhradní zámek `.write.lock`. Obnova ověří původní revizi a shodu výsledku se žurnálem. Po propláchnutí dočasného souboru kontroluje živý katalog a znovu porovná původní revizi před každým pokusem o atomický přesun. První publikace přesouvá soubor bez přepsání.

##### Ověření D4.5

- Uzamčený Release build celého `RadimHub.slnx` prošel na Windows x64 bez chyb a varování. Příkaz byl `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-07d45/build`.
- `RadimHub.Tests --settings-xml-workspace-apply` prošel 7/7. Pokryl společný Merge a Replace, pořadí uživatelských předvoleb, místní a importované HTTP, přemapování a resety, schémata 1 a 2, chybějící, prázdný a bajtově nezměněný workspace, determinismus, odlišnou revizi ze žurnálu a chybějící skutečnou referenci. Závod s úpravou i prvním vytvořením zachoval bajty druhého zapisovatele.
- Při skutečném zabití procesu před publikací zůstal původní workspace a propláchnutý dočasný soubor odpovídal cílové revizi. Po zabití těsně po publikaci odpovídal její živý soubor. V obou případech žurnál evidoval aplikovaný katalog a záměr zápisu workspace. Při zachyceném selhání před přesunem zůstaly obě ověřitelné kopie. Blokovaný žurnál evidoval záměr vrátit katalog a workspace potvrzený v původním stavu.
- Nově naměřené regrese pokryly osm scénářů plánování D3.6 a devět příprav a kopií D4.3 (17/17), validaci živého kontextu (7/7), XML export (12/12), vybrané scénáře koordinované aplikace a publikace katalogu (5/5 a 5/5) a sdílený koordinátor se souborovou publikací, souběhem a evidencí (6/6). Rozsah vychází ze změn čtení revizí, ověření obou cílů, formátu workspace a sdíleného zápisu.
- Čistě katalogové regrese indexace, retence a migrace, úplnou regresní sadu, benchmarky a vizuální kontrolu jsme neopakovali. D4.5 nemění katalogové schéma, zapisující kód SQLite, indexaci či UI. Testy pádů ukončovaly proces na místním svazku. Výpadek napájení a úplný návrat publikovaných dat zůstávají mimo toto ověření.

##### Omezení D4.5

- Pokud druhý cíl selže po publikaci katalogu, koordinátor zahájí návrat. D4.5 ponechá již publikovaný katalog a zablokuje operaci s žurnálem `pending`, ukazatelem `active` a původními kopiemi. Po zabití procesu těsně před publikací může zůstat `workspace.json.<guid>.tmp`. Jeho obsah lze porovnat s připravenou revizí. Samotné jméno dočasného souboru neurčuje, které operaci patří. Obnova publikovaných dat a práce se zbytkovými soubory patří do D4.6.
- Zámek serializuje spolupracující zapisovatele. Nekooperující zásah mezi poslední kontrolou revize existujícího souboru a přesunem zůstává mimo tento protokol. Produkční bránu, blokování zápisů po obnově a řízené ukončení starého editoru řeší D5 a SPB-07E.
- XML Feed Explorer a `RadimHub.Storage` v této etapě nevydáváme. Ukládají do dosavadních schémat a produkční aktivace obnovy se posoudí se zapojením do RH-050.

#### Schválené zadání SPB-07D.4.6 a návrh rozdělení k review

Výchozím bodem je uzavřená D4.5 na `ea37aa7`. D4.6 má vrátit oba XML cíle v opačném pořadí a umožnit opakované zotavení po pádu. Produkční aktivace, vydání komponent, main, publikace do `artifacts/current/` a automatická retence čekají na další etapy. Následující rozdělení je návrh ke společnému posouzení.

| Navržený blok | Rozsah a cílené ověření |
|---|---|
| **D4.6.1 – koordinátor a ochranná kopie** | Svázat otisk ze žurnálu s identitou kopie drženou od ověření až do konce použití. Při startovním zotavení získat potřebné zámky ve schváleném pořadí a pod bránou znovu ověřit operaci i kroky. Zachovat stávající žurnál. Před prvním návratem prověřit všechny cíle. Původní stav přeskočit, očekávaný vracet jen pro přípustnou fázi, při cizím či neověřitelném stavu zastavit zápisy. Ověřit záměnu, poškození a nedostupnost kopie, cizí živou revizi a opakování po konfliktu sdílení či známém SQLite kódu 1546. Přechodná nedostupnost zachová evidenci a možnost dalšího pokusu, včetně blokování zapisovatelů a startu editoru. |
| **D4.6.2 – návrat existujícího katalogu v15** | Z ověřené kopie transakčně vrátit jen řádky zasažené aplikací. V zapisující transakci nejprve ověřit očekávanou živou revizi, vrátit konfiguraci, oprávnění, validátory, stav generací, ochranné vazby a přesnou původní značku. Ověřit původní revizi ještě před COMMIT. U Merge a Replace porovnat i skutečné hodnoty řádků a zachování historie. Ověřit nedostatek prostoru, cizí změnu a skutečné zabití procesu před i po návratovém COMMIT. |
| **D4.6.3 – návrat souborů a společné zotavení** | Nový katalog po kontrole očekávané revize, identity, provozních dat a sidecarů uzavřít pro SQLite a odpojit ověřený soubor atomickým přejmenováním bez přepsání do chráněného umístění na stejném svazku. Workspace vrátit přes `DocumentFile` k přesným původním bajtům nebo bezpečně k absenci. Ověřit souběžnou náhradu a první vytvoření. Na skutečných cílech ověřit pořadí workspace → katalog, kombinace existujících a chybějících cílů, pád mezi aplikacemi, opakovaný pád během obou návratů, nedostatek místa při aplikaci i zotavení a úspěšné opakování po uvolnění zámku. Zachovat ochranné kopie a nejednoznačné artefakty stagingu včetně dočasných workspace. Název, GUID ani shoda obsahu neopravňují k automatickému smazání. |

Uživatel schválil všechny tři bloky a zahájení D4.6.1 na `175d5af`. Při startovním zotavení se po získání koordinačních zámků a brány znovu ověří totožnost operace i celý obsah žurnálu. Ochrana fyzické identity kopie trvá od ověření otisku až do konce použití, včetně otevření přes cestu v SQLite. Přechodná nedostupnost zachová evidenci, další pokus znovu ověří kopie i revize. Součástí ověření jsou cílené regrese stávajících konzumentů koordinátoru. Uživatel schválil samostatný commit D4.6.1 a push do pracovní větve. D4.6.2 čeká na společné review.

Implementační ověření zahrne uzamčený Release build, nové cílené testy a regrese dotčených konzumentů. Po zabití potomka rodič vyčká na signalizaci procesového handlu podle D4.1. Rozsáhlé nezměněné sady a benchmarky patří do D4.7 po společném review.

##### Implementace D4.6.1

- Koordinátor otevře všechny potřebné ochranné kopie ještě před prvním návratovým zápisem. Vypočítá SHA-256 z otevřeného handlu, porovná ho se žurnálem a pod stejnou ochranou ověří původní logickou revizi. Handle kopie zakazuje zápis i odstranění. Handly nadřazených adresářů chrání cestu před přejmenováním a kód odmítá přesměrované a offline položky. Soubory a adresáře zůstanou otevřené po celý rollback. Adaptéry dokumentů čtou přímo z ověřeného handlu a SQLite může použít chráněnou cestu k samostatné kopii otevřené read-only v režimu `immutable`.
- Startovní zotavení přečte předběžnou evidenci v soukromém kořeni, v pořadí cílů získá koordinační zámky a následně výhradní bránu. Pod bránou se musí shodovat existence `pending`, ukazatel `active`, identita operace, potvrzený otisk plánu, stav žurnálu i všechny jeho kroky. Při změně se další postup zastaví bez zásahu do cílů. Po ověření kopií se zkontrolují všechny živé revize. Při zápisu se každý cíl znovu prověří a postupuje se v opačném pořadí.
- Známý konflikt sdílení či zámku Windows, držený mapovaný soubor a rozpoznaná nedostupnost SQLite (busy, locked nebo rozšířený kód 1546 u XML) vracejí `Deferred`. Koordinátor zachová evidenci. Spouštění editorů a běžné zápisy čekají na dokončené zotavení. Další pokus provede všechny kontroly znovu. Prokázaný nesoulad živé revize nebo fáze kroku, chybějící kopie uvedená v žurnálu či nesouhlas jejího otisku mohou uložit trvalý `Blocked`. Neověřitelný stav zastaví aktuální pokus a zápisy a zachová poslední doloženou fázi žurnálu.
- Formát žurnálu zůstává stejný. Úspěšný návrat uvolní kopie a adresářové handly před archivací. Pád uprostřed rollbacku umožní znovu přeskočit již obnovené cíle. Přerušené a nejednoznačné artefakty se dál uchovávají.
- Blok mění kontrakt `IRestoreTarget`, jádro obnovy, jeho integraci v Shellu a adaptéry dokumentů, XML a Rozcestníku. Samostatné vydání teď nemá smysl, protože návrat XML a jeho produkční zapojení následují v dalších blocích. D4.6.2 naváže transakčním návratem katalogu, D4.6.3 návratem workspace a odpojením nového katalogu.

##### Ověření D4.6.1

- Uzamčený Release build celého řešení prošel na Windows bez varování a chyb. Příkaz byl `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-07d461/build`.
- Pět nových scénářů pokrylo stabilní identitu kopií při návratu včetně pokusu o přepsání a přejmenování adresáře, výměnu operace i změnu fáze stejného žurnálu během získávání zámků, zamčenou kopii a její následnou změnu, opakování po vložené chybě SQLite 1546, zablokování startu editoru a skutečně obsazený koordinační zámek XML. Testy po zabití potomka čekaly na signál procesového handlu. SQLite 1546 byl vložen jako chyba ovladače. Konflikty sdílení a koordinační zámky byly skutečné.
- Celkem prošlo 68 cílených scénářů. Sdílený koordinátor 18/18, integrace 8/8, XML kopie 9/9, katalog 5/5, workspace 3/3, Shell 6/6, Rozcestník 4/4, Image Converter 3/3, Kalendář 11/11 a průvodce obnovou 1/1. Výsledky jsou nově naměřené. Vizuální kontrola ověřila zobrazení stavů `Blocked` a `RolledBack` v průvodci. Odložený start editoru a text výsledku `Deferred` pokrývají automatizované integrační testy.
- Výběr regresí sleduje přípravu ochranných kopií, zápis a zotavení na sdíleném koordinátoru i chování dotčených hostitelů. Kompletní sady, benchmarky a kvalifikace výpadků média patří do dalších etap. Návrat publikovaných XML dat se ověří v D4.6.2 a D4.6.3.

##### Schválené zadání D4.6.2

Uživatel uzavřel D4.6.1 na `1154b5f` a schválil návrat existujícího katalogu v15. SQLite otevře kopii drženou přes `VerifiedRecoveryCopy` v režimu read-only a immutable. V zapisující transakci se ověří očekávaná živá revize a vrátí se zasažené řádky včetně přesných validátorů, místních oprávnění, stavů generací, pozastavení, ochranných vazeb a původní značky. Před COMMIT se ověří referenční integrita, ovlivněné hodnoty a původní revize.

Ověření zahrne Merge a Replace, přímé porovnání historie a dotčených řádků, cizí změnu, poškozenou a nedostupnou kopii, nedostatek místa, pád před i po návratovém COMMIT a opakované zotavení. Uživatel schválil uzamčený Release build, cílené regrese, samostatný commit a push do stávající větve. D4.6.3 s návratem workspace a odpojením nového katalogu čeká na společné review.

##### Implementace D4.6.2

- Koordinátor drží `VerifiedRecoveryCopy` včetně její cesty po celou dobu návratu. SQLite ji připojí jako samostatnou databázi přes `mode=ro&immutable=1` a ověří režim read-only. V zapisující transakci se porovná živá revize se závaznou očekávanou revizí. Značka musí navazovat na původní sekvenci a identifikovat operaci obnovy.
- Výslovný seznam tabulek určuje povolený rozsah zápisu. Rollback odstraní přidané řádky v opačném pořadí referencí, doplní odebrané řádky a změní jen hodnoty odlišné od kopie. U zdrojů a sémantických polí nejprve uvolní kolidující unikátní pozice a klíče. Referenční vazby zůstanou zapnuté a kontrola po dokončení prověří celé schéma. Vedlejší zápis triggerem nebo kaskádou ukončí návrat bez COMMIT.
- Ověření změn generací připustí jen návrat stavu u generace chráněné aplikovanou operací. Ostatní hodnoty generací musí přesně souhlasit s kopií. Pozastavení, ochrany i jejich vazby na snapshoty z dřívějších operací zůstanou zachované. Validátor, který v živém katalogu zůstal, musí souhlasit s kopií včetně hodnot, jež logická revize pokrývá jen počtem. Po návratu se porovná obsah všech dotčených tabulek, referenční integrita a původní logická revize.
- Společný commit vezme při rollbacku původní sekvenci i původní text identifikátoru operace přímo z kopie. Vrácenou značku ověří ještě v transakci. Opakované zotavení rozpozná původní katalog podle jeho revize a dokončí žurnál. Skutečné `SQLITE_FULL` vede k `Deferred` s blokovaným přístupem k zápisu a možností nového ověření po uvolnění místa.
- XML knihovna a modul dodávají další část rozpracované obnovy v15. Samostatné vydání se v tomto bloku nezakládá. Produkční zapojení zůstává součástí navazujících etap RH-050.

##### Ověření D4.6.2

V review uživatel přijal transakční architekturu a schválil doplnění přesného read-only ověření při přeskočení již obnoveného katalogu a negativního testu vedlejšího účinku triggeru. Výkonnost SQL porovnání a kompatibilita se starším vydáním patří do závěrečné kvalifikace. D4.6.3 čeká na uzavření review.

- Před prvním návratovým zápisem koordinátor dá již původním cílům možnost přesné kontroly proti držené kopii. Totéž platí, pokud cíl dosáhne původní revize mezi předběžnou kontrolou a vlastním krokem. XML k tomu otevře živý katalog read-only a ověřenou kopii immutable. Opět použije stejné SQL porovnání konfigurace, validátorů, ochranných vazeb, stavů generací a značky. Porovná i metadata generací, akvizice, pokusy, pozorování, porovnání struktur a monitorovací historii. Rozsah vynechává indexované záznamy, hodnoty a dočasné piny. Nesouhlas řádků zastaví zotavení a ponechá ochranné kopie a žurnál.
- Negativní test vytvoří trigger, který při návratu stavu generace změní historické pozorování mimo povolenou projekci. Rozdíl mezi `total_changes()` a `changes()` musí odmítnout COMMIT. Test ověří úplný návrat rozpracované transakce a shodu živého katalogu i ochranných artefaktů se stavem před tímto pokusem.
- Uzamčený Release build prošel s 0 chybami a 0 varováními. Prošly dva nové scénáře a osm přímo dotčených regresí. Test po skutečném pádu po návratovém COMMIT odmítl změněný validátor i změněný historický záznam při shodě původní logické revize. Kontrolní průchod dokončil žurnál bez dalšího návratového zápisu. Test triggeru potvrdil účinnost stávající ochrany proti vedlejším zápisům. Nově naměřené logy jsou v `artifacts/spb-07d462-review/`. Výkonnost a ověření proti staršímu vydání zůstávají pro závěrečnou kvalifikaci.

- Uzamčený Release build celého řešení prošel bez chyb a varování. Příkaz byl `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-07d462/build`.
- `--settings-xml-catalog-rollback` prošel 6/6. Merge a Replace porovnaly všechny řádky i schéma katalogu s původním stavem a ověřily zachování identity živého souboru a fyzického otisku ochranné kopie. Fixture zahrnovala pořadí zdrojů, přesun sémantického pole mezi skupinami, místní důvěru, původní hodnoty validátorů, stav generace i starší ochrany, akvizice, pozorování, pokusy a piny. Replace použil poslední dostupnou sekvenci v aplikované značce a vrátil přesnou původní značku.
- Cizí zápis po předběžném ověření odmítla kontrola uvnitř transakce. Změnu hodnoty přeživšího validátoru test zachytil i při shodě logické revize. Držený soubor kopie vyvolal `Deferred`, poškozený otisk zablokoval návrat. Omezení počtu SQLite stránek vyvolalo skutečné `SQLITE_FULL` a další pokus dokončil návrat. Zabité procesy před a po návratovém COMMIT ponechaly očekávaný nebo původní katalog. Rodič vyčkal na procesový handle a další zotavení dokončilo žurnál. Po COMMIT už další pokus katalog nezapisoval.
- Nově naměřené regrese pokryly aplikaci katalogu 5/5, publikaci nového katalogu 4/4, pracovní prostor a selhání jeho publikace 3/3, ochranné kopie 4/4 a koordinátor 5/5. Prošla také sada `d42` včetně rozšířeného auditu společného commitu. Srovnání se starým vydáním sada přeskočila kvůli chybějící knihovně v `artifacts/current/`.
- Výběr regresí sleduje společný commit SQLite, návrat přes koordinátor a oba XML cíle. Úplná regresní sada, výkonnostní kvalifikace a výpadky média zůstávají na později. Skutečné zotavení zde vrací existující katalog. Návrat již publikovaného workspace a odpojení nového katalogu pokryje D4.6.3.

##### Schválené zadání D4.6.3

Uživatel uzavřel D4.6.2 na `f178710` a schválil návrat workspace, odpojení nově publikovaného katalogu a společná zotavení. Kontrola kódu potvrdila, že pořadí cílů, práce s ověřenými kopiemi, žurnál a opakování zotavení již zajišťuje koordinátor. Chybí obě souborové návratové operace a koordinační zámky pro první aplikaci katalogu, která může publikovat nový soubor.

Workspace vrátí přesné původní bajty nebo původní absenci. Odpojený katalog zůstane jako ochranný artefakt na stejném svazku. Před odpojením se ověří očekávaná revize, identita souboru, absence provozních dat a sidecarů a volná cílová cesta. Ověření pokryje všechny kombinace původní existence, kolize, souběh, prostor a pády procesu během společného návratu. Schválený commit a push patří na stávající větev. D4.7 čeká na společné review.

##### Implementace D4.6.3

- Existující workspace se obnoví z bajtů `VerifiedRecoveryCopy`. `DocumentFile` pod zámkem zapisovatele těsně před atomickou publikací ověří očekávanou revizi i identitu živého souboru. U původně chybějícího workspace ověříme totožnost a obsah i pod výhradním Windows handlem, který použijeme k odstranění právě tohoto souboru. Pro nahrazení existujícího workspace platí hranice z D4.1 pro nekooperující proces mezi závěrečnou kontrolou a přejmenováním.
- Katalog poprvé publikovaný obnovou má vlastníka a ACL pro vlastníka a SYSTEM. Před prvním návratovým zápisem koordinátor ověří očekávanou revizi včetně značky operace, integritu katalogu, nepřítomnost provozních řádků a sidecarů i volnost ochranné cesty. Při odpojení tyto kontroly zopakuje. Po zavření SQLite spojení převezme výhradní Windows handle, ověří totožnost a fyzický otisk a přesune katalog na stejném svazku bez přepsání do chráněné složky `staging/catalog-detached`. Pokud proces spadne po přesunu se zapsaným `RollbackIntent`, při opakování se ověří i zachovaný katalog.
- Aplikace běží katalog → workspace, návrat workspace → katalog. První publikace katalogu získá stejné koordinační zámky před globální bránou jako existující katalog. Zámky se mohou připravit ještě před vznikem datového souboru. Zjištěná neshoda přejde do `Blocked`. Rozpoznaný přechodný zámek nebo nedostatek místa vrátí `Deferred`, zachová `pending` a `active` a další pokus znovu provede kontroly. Opuštěné dočasné soubory a odpojené katalogy zůstávají k posouzení. Automatická retence se nezapíná.

##### Ověření D4.6.3

- Uzamčený Release build celého řešení prošel bez chyb a varování. Prošlo všech 7 nových scénářů `RadimHub.Tests --settings-xml-file-rollback` nad skutečným katalogem v15 a workspace. Matice porovnává přesné bajty workspace, databázové řádky, revize, otisky kopií, identitu odpojeného souboru a pořadí návratu. Další scénáře prověřují cizí soubor i se shodnými bajty, stávající i pozdní kolizi cíle, pozdní SQLite sidecar, provozní řádek mimo logickou revizi a ztrátu odpojeného artefaktu před dokončením zotavení.
- Při skutečném ukončení procesu test čeká na signalizovaný procesový handle. Pokrývá pád mezi aplikacemi, opakovaný pád před a po návratu workspace i před a po odpojení katalogu, a pokračování po návratovém COMMIT existujícího katalogu. Zkouška zamyká workspace i katalog skutečnými handly a používá i živého čtenáře SQLite. Nedostatek prostoru při návratu souborů a zápisu žurnálu je injektovaný jako Windows `ERROR_DISK_FULL`. Regrese návratu existujícího katalogu vyvolává skutečné `SQLITE_FULL`.
- Prošlo 33 z 33 přímých regresí. První publikace katalogu 6/6, aplikace workspace 7/7, transakční návrat existujícího katalogu 5/5, práce s ochrannými kopiemi 3/3, pořadí zámků a katalogová aplikace 3/3, sdílený koordinátor 9/9. Úplná sada, výkon velkého SQL porovnání a kompatibilita se starším vydáním patří do závěrečné kvalifikace. Logy jsou v `artifacts/spb-07d463/`. Pro zopakování na jiném počítači je potřeba nové sestavení.

##### Připomínka P2 z review D4.6.3

Review `e6b4b13` schválilo architekturu návratu, ochranu katalogu a zamykání. Podmínka `RollbackIntent` vynechává kontrolu ochranného artefaktu po zaznamenání `Reverted`. Schválená oprava rozliší dokončené odpojení od kroku bez publikace v existujícím žurnálu. Cílené ověření pokryje skutečný pád po uložení kroku, dokončení s platným artefaktem, odmítnutí chybějícího či poškozeného artefaktu a běh bez publikace.

Žurnál zapisuje `Unpublished` pro plánované první vytvoření, které při návratu našlo původní absenci bez potvrzené publikace nebo návratového záměru. U `Reverted` vyžaduje koordinátor důkaz odpojení při opakovaném zotavení i před terminálním zápisem. Stav `Applied` už prokazuje publikaci, proto při neočekávané absenci rovněž vyžaduje důkaz. Pokud katalog s `ApplyIntent` zmizí po ověření publikované revize během zotavení, koordinátor zachová dosavadní fázi kroku a zastaví se. Chybějící nebo prokazatelně poškozený artefakt zablokuje zotavení a zanechá `pending` i `active`. Rozpoznaná dočasná nedostupnost zůstává opakovatelná.

Dřívější rozpracovaný žurnál s `Reverted` pro původně nepřítomný katalog neříká, zda k odpojení došlo. Oprava v této situaci vyžaduje ochranný artefakt i za cenu blokování staršího kroku bez publikace. Dříve dokončené archivy jsou nadále čitelné.

Uzamčený Release build celého řešení prošel bez chyb a varování. Prošlo všech pět nových případů `RadimHub.Tests --settings-xml-file-rollback --only review`. Skutečný proces se ukončí po uložení kroku a před terminálním zápisem. Po restartu platný artefakt umožní dokončení bez návratového zápisu, zatímco chybějící a poškozený zachovají blokovaný žurnál a zákaz zápisů. Test bez publikace ověřuje `Unpublished` v rozpracovaném i terminálním žurnálu. Další test ověřuje blokování při zmizení již pozorovaného katalogu se zapsaným `ApplyIntent`. Logy jsou v `artifacts/spb-07d463-review/`. Pro zopakování na jiném počítači je potřeba nové sestavení.

Prošlo všech 15 přímých regresí. Souborové návraty a odpojení katalogu 5/5, obnovení existujícího katalogu po pádu a kontrola jeho řádků 2/2, fáze žurnálu a zotavení ve sdíleném koordinátoru 8/8. Výkon a kompatibilita se starším vydáním zůstávají pro závěrečnou kvalifikaci.

#### Schválené zadání SPB-07D.4.7 (5. 12. 2026)

Uživatel uzavřel D4.6.3 na `7312da2` po vypořádání připomínky P2. D4.7 je poslední blok datové etapy D4 a první společná souhrnná kontrolní brána.

- **Nezbytnost.** Nejdřív porovnat akceptační kritéria se skutečným kódem, testy a výsledky. Oddělit splněné požadavky od skutečných mezer. Využít dosavadní výsledky, neopakovat beze změny crash testy a benchmarky a nevytvářet paralelní infrastrukturu. Opravovat jen prokázané nálezy a regrese volit cíleně.
- **A. Výkon.** Změřit přesné SQL porovnání na velkém katalogu, a to čas, paměť a dočasné soubory. Zaměřit se na konfiguraci, historii, validátory a metadata generací. Indexované produktové hodnoty plošně neporovnávat.
- **B. Kapacita.** Prověřit požadavky migrace, ochranných kopií, aplikace a návratu, fyzické svazky a součet na stejném svazku. Ověřit shodu výpočtu volného místa mezi migrací a obnovou a bezpečné chování při nedostatku místa.
- **C. Kompatibilita.** Ověřit skutečné starší vydání, bezpečné odmítnutí nepodporované verze a dříve přeskočený test. Zachovat data a záruky migrace.
- **D. Koordinace.** Ověřit zámky a globální bránu, schválené pořadí zámků, zapisovací cesty včetně inicializace a první publikace a čtecí operace bez zápisu. Zachovat kopie, historii, žurnály a blokování při nesouladu.
- **E. Omezení.** Rozlišit ověřené, otevřené omezení a práci pro SPB-08. Simulaci nevydávat za provozní test. Týká se to okna nekooperujícího zápisu workspace, nekvalifikovaných úložišť a rozdílu mezi simulovaným nedostatkem místa a skutečnou chybou SQLite.
- **Výstup.** Přehled akceptačních kritérií D4.1–D4.7 se stavem a důkazy, nová měření, nálezy, opravy, rizika a doporučení GO/NO-GO pro D4. Aktualizovaná dokumentace, cílené testy a uzamčený Release build. Commit a push do `feature/settings-profiles-backup`. `main`, verze komponent, `artifacts/current` ani `docs/roadmap-v3` se nemění. D5 začne až po společném review D4.

##### Kontrola nezbytnosti

| Oblast | Doloženo dříve | Mezera před D4.7 | Postup v D4.7 |
|---|---|---|---|
| Výkon čtení a SQL porovnání | Funkční testy na malých katalozích. Reference D2 (5 957 288 bajtů, 510 revizí) jen pro export. | Žádné měření na velkém katalogu s historií a indexem. D2.1, D3.4, D3.6 a D4.3 to výslovně odkládají sem. | Nová kvalifikace `--settings-xml-qualification` nad syntetickým katalogem 2,4 GB. |
| Kapacita | Součet po svazcích, hranice `Required − 1`, podvržené svazky, skutečné `SQLITE_FULL` (D4.2, D4.3, D4.6.2). | Vzorec růstu WAL a dočasných souborů bez měření. | Porovnání skutečných kopií a růstu s odhadem na velkém katalogu. |
| Kompatibilita | `d42` krok se starším sestavením, na tomto počítači `SKIP`. | Starší vydání nebylo k dispozici. | Sestavení `origin/main` (`63c2e67`, XmlFeeds 0.3.0) do `artifacts/spb-07d47/legacy-bin` a test s daty staršího sestavení. |
| Koordinace a čtení bez zápisu | Audit D4.1, testy D4.4.2, D4.4.3 a D4.6.1–D4.6.3. | Bez mezery v kódu. | Audit pořadí v koordinátoru a kontrola nezměněných souborů při všech čteních kvalifikace. |
| Omezení | Popsaná v D4.1, D4.4.2, D4.5 a D4.6.3. | Chyběl souhrn a zařazení. | Souhrn v části „Omezení po D4.7“. |

##### Kvalifikační měření

- **Fixture.** `RadimHub.Tests --settings-xml-qualification` vytvoří doménovým API katalog v14 se 41 feedy a 521 autorskými revizemi s definicemi kolem 6 MB, tedy ve tvaru reference D2. Hromadným SQL doplní historii:
  - 200 000 akvizic se stejným počtem pozorování struktury a pokusů o aktualizaci;
  - 600 000 vazeb `ObservationRevisions`;
  - 20 000 porovnání struktur podle revize a 20 000 monitorovacích událostí;
  - 120 generací;
  - aktivní index s 1 000 000 záznamů, těly po 1 000 bajtech a 2 000 000 indexovaných hodnot.

  Výsledná DB má 2 424 549 376 bajtů. Příchozí záloha mění osm názvů, čtyři politiky, přidává čtyři feedy s 52 revizemi a novou skupinu.
- **Měřené veličiny.** Každý krok vypisuje řádek `MEASURE` s časem, přírůstkem soukromé paměti procesu, maximem haldy SQLite a špičkou dočasných souborů SQLite. Dočasné soubory jsou přesměrované do soukromé složky. Studená měření před krokem vyprázdní mezipaměť souboru otevřením bez bufferování.
- **Prostředí.** Windows 11 x64, 16 vláken, 16 GB RAM, SQLite 3.53.3, .NET 10.0.15. Data leží na HDD Seagate ST3000DM007 (SATA). Při studeném úplném průchodu b-stromy čte proces jen asi 8 MB/s. SSD ani síťové úložiště se neměřily.
- **Spuštění.** Volby `--records`, `--acquisitions`, `--feeds`, `--keep` a `--reuse <běh>` pro opakování nad uloženou šablonou. Diagnostika má volby `--migration-probe` a `--migration-real`. Logy jsou v `artifacts/spb-07d47/` (`full-baseline.log` před opravou, `full-fixed2.log` po ní, `migration-real*.log`). Na jiném počítači je potřeba nové sestavení a fixture (asi 20 minut).

| Krok na katalogu 2,4 GB | Před opravou | Po opravě | Paměť a dočasné soubory |
|---|---|---|---|
| `ReadRevision` (snímek s historií), teplá mezipaměť | 12,2–12,8 s | 1,3–2,2 s | do 32 MiB procesu, halda SQLite 4,2 MiB, dočasné 23,8 MiB |
| `ReadRevision`, vyprázdněná mezipaměť | přes 15 s, `XmlBackupReadDeadline` | 7,6–9,3 s | stejné |
| Export (snímek bez historie) | 11,6 s teplá | 0,09–0,14 s teplá, 1,4 s studená | do 19 MiB |
| Sestavení plánu se studeným startem (12 rozhodnutí, opakovaná kola) | selhalo na limitu | 23,9 s | 299 MiB procesu, dočasné 23,8 MiB |
| Náhled potvrzeného plánu | selhalo na limitu | 8,0 s | 29 MiB |
| Potvrzená obnova přes koordinátor | nespustitelná | 201 s pod bránou: příprava 150 s, zkouška 38 s, katalog 8,7 s, workspace 0,2 s | 137 MiB, halda SQLite 4,2 MiB |
| Vrácená obnova (selhání po obou cílech) | nespustitelná | 245,5 s: aplikace 184,7 s, otevření kopií 37 s, návrat workspace 0,1 s, katalogu 17,7 s | 82 MiB, dočasné 23,9 MiB |
| Přesné SQL ověření návratu (`VerifyRestoredOriginal`) | nespustitelné | 4,6 s | halda SQLite 8,1 MiB, dočasné 23,8 MiB |
| Komponenty: kopie, ověření kopie, zkušební aplikace | — | 49,4 s, 31,9 s, 7,5 s | do 115 MiB |
| Ověřovací otevření katalogu (`quick_check` a FK celé DB, beze změny od v14) | 11–12 s teplá | 10,7–11,7 s teplá, 189 s studená | 2,4 MiB haldy |
| `quick_check`, FK a `integrity_check` celé DB, teplá mezipaměť | 6,0 s, 4,7 s, 19,7 s | beze změny | — |
| Migrace v14→v15 při otevření modulu | 544 s a 681 s hned po naplnění | 621 s a 655 s na usazeném souboru se studenou mezipamětí, 146 s s teplou | 23–64 MiB, dočasné 23,8 MiB |

Rozpad migrace na usazeném souboru se studenou mezipamětí a bez vzorkovače trval 621 s. Kontroly zdroje, obsahová projekce a záloha do kopie trvaly 578 s, ověření kopie 32 s, značka a závěrečné kontroly 11 s. Sonda stejné sekvence s teplou mezipamětí trvala 146 s. Kontroly zdroje trvaly 10,6 s, `CatalogCopy.Create` 76 s a první `quick_check` po kopii 45 s, protože kopie vytlačila zdroj z mezipaměti. Čas tedy určují náhodná čtení celé DB z HDD, ne samotná migrace.

##### Nálezy a opravy D4.7

1. **N1 – opraveno: snímek katalogu nestihl 15s limit.**
   - **Nález.** `ReadBackupSnapshot` spouštěl `quick_check` a `foreign_key_check` nad celou DB uvnitř 15s limitu čtení z D2. Na katalogu 2,4 GB trvala kontrola i s teplou mezipamětí přes 12 s, se studenou přes 15 s. Sestavení plánu i náhled selhaly s `XmlBackupReadDeadline`, takže obnovu velkého katalogu nešlo vůbec provést. Ve výchozím běhu proto selhaly oba scénáře obnovy. Stejné čtení používá i export zálohy.
   - **Oprava.** `CheckSnapshotTables` kontroluje přesně tabulky, které snímek čte. Konfigurace, značka a místní stav obnovy se čtou a hashují po řádcích, proto dostanou `quick_check(tabulka)` s indexy a `foreign_key_check(tabulka)`. Historie se jen sčítá, proto dostane `foreign_key_check(tabulka)`. Každý započtený řádek tak odkazuje na existující položku.
   - **Chování při poškození.** Poškozenou stránku, kterou narazí čtení, SQLite odmítne. `SQLITE_CORRUPT` a `SQLITE_NOTADB` se nově překládají na stejné `XmlBackupCatalogIntegrity` jako neúspěšná kontrola.
   - **Úplné kontroly zůstávají** při každém otevření katalogu, v migraci a v ověření ochranných kopií (`integrity_check`). Zůstává i FK kontrola celé DB před COMMIT aplikace a návratu.
   - **Varianty za studena** (Python nad stejnou DB s vyprázdněnou mezipamětí): kontrola struktury všech čtených tabulek 21,2–21,6 s, zvolená varianta 8,5–8,6 s, samotná čtení 3,9–4,8 s.
   - **Test.** Nový krok „snapshot integrity scope“ poškozuje skutečné stránky DB. Poškozená tabulka historie, index konfigurace, místní stav a FK porušení historie se odmítnou. Bez historie se historie nečte. Poškozený index generace snímek nezastaví, ale otevření katalogu ho odmítne jako `DamagedCatalog`.
2. **N2 – omezení k rozhodnutí před aktivací v D5: délka migrace na HDD.**
   - **Měření.** Migrace katalogu 2,4 GB drží bránu zapisovatelů 10–11 minut se studenou mezipamětí na HDD a asi 2,5 minuty s teplou. Během té doby se modul neotevře.
   - **Příčina.** Dva úplné průchody kontrol zdroje (schválený krok 8 v D4.2), kopie a její úplné ověření.
   - **Doporučení.** Před produkční aktivací zúžit závěrečnou kontrolu po vytvoření značky na nové tabulky, protože celou DB ve stejné zapisovací transakci už ověřil krok 5. Doplnit zobrazení průběhu nebo provádět migraci mimo kritickou cestu otevření.
   - **Stav.** Změna schváleného postupu D4.2 se v D4.7 neprovádí.
3. **N3 – omezení existující už ve v14: ověřovací otevření celé DB.** Každé otevření katalogu dělá `quick_check` a FK celé DB. Na katalogu 2,4 GB to trvá 11 s s teplou mezipamětí a 189 s se studenou na HDD. D4 toto chování nezměnila. Patří do kvalifikace SPB-08 a návrhu produkčního otevírání v D5.
4. **N4 – rozhodnutí o indexu podle revize: index se nepřidává.** Agregace historie podle revize trvají v teplém snímku 0,6–0,7 s. Transakční návrat katalogu včetně kaskád 52 přidaných revizí nad 600 000 vazbami trval 17,7 s a přesné ověření 4,6 s. Index by změnil definici v15, kterou `ReadMarker` hlídá bez dalších indexů, a zrychlil by jen menší část času.
5. **N5 – kapacita odpovídá odhadům.**
   - **Migrace.** Kopie má 2 424 549 376 bajtů při požadavku `CatalogCopy.Required` 2 667 004 313 bajtů.
   - **Obnova.** Archiv kopií má 2 424 551 754 bajtů při požadavku obnovy 2 669 102 066 bajtů. Datový požadavek je 51 328 319 bajtů, přitom katalog po potvrzené obnově vzrostl o 659 456 bajtů.
   - **Dočasné soubory.** Agregace a porovnání vytvoří do 24 MiB dočasných souborů SQLite v `TMP`, obvykle na systémovém svazku. Ten preflight nepočítá. Rezerva katalogu má 16 MiB na datovém svazku. Jde o nízké riziko, pevné místo pro `TMP` se nezavádí.
   - **Shoda výpočtů.** Migrace i obnova používají stejné `CatalogCopy.Required` a volné místo podle svazku cesty. Rozdíl `DriveInfo` a `GetVolumePathName` je u odmítnutých reparse pointů bez dopadu.
6. **N6 – dvojí aplikace.** Zkušební aplikace (`ExpectedRevision`) stojí 7,5 s, skutečný zápis katalogu 8,0–8,7 s. Celkovou dobu pod bránou určuje ochranná kopie, tedy záloha 2,4 GB (49 s) a její ověření (32 s). Rozhodnutí 1 z D4.4 zůstává v platnosti.

##### Kompatibilita, koordinace a čtení bez zápisu

- **Starší vydání.** `RadimHub.XmlFeeds.Tests d42` prošla 13/13 s `RADIMHUB_OLDER_BUILD` nastaveným na sestavení `origin/main` (`63c2e67`, `RadimHub.XmlFeeds` 0.3.0.0). Starší sestavení v odděleném `AssemblyLoadContext` založilo katalog v14 a zapsalo skupinu. Nové sestavení ho migrovalo přes ověřenou kopii se shodným obsahovým otiskem a skupinu přečetlo. Starší sestavení pak v15 odmítlo `UnknownCatalog` bez zápisu. Bez proměnné test dál čte `artifacts/current`.
- **Pořadí zámků.**
  - `RestoreCoordinator.Apply`: koordinační zámky cílů (`AcquireApplyCoordination`), globální brána (`EnterWriter`), úložiště.
  - `Recover`: koordinační zámky, brána (`Acquire`), nové ověření evidence.
  - `Validate`: jen brána a čtení.
  - Migrace: brána, SQLite transakce. To odpovídá rozhodnutí 2 po D4.1. D4.7 tyto cesty nemění.
- **Čtení bez zápisu.** Kvalifikace kontroluje, že ověřovací otevření, `Verify`, kontroly PRAGMA, `ReadContent`, teplé i studené `ReadRevision` a export nemění soubory modulu. Read-only charakter validace a ověřovacího otevření dál pokrývají `--settings-xml-live-validation` a `d42`.

##### Omezení po D4.7

| Bod | Stav |
|---|---|
| Snímek kontroluje strukturu jen čtené konfigurace a místního stavu | Ověřené rozhodnutí D4.7. Celou DB kontroluje otevření, migrace a kopie. |
| Délka migrace a ověřovacího otevření velkého katalogu na HDD | Omezení. Rozhodnutí před aktivací v D5, kvalifikace SPB-08. |
| Bránu drží obnova velkého katalogu 3–4 minuty, hlavně kvůli kopii | Omezení schváleného návrhu D4.3. Zapisovatelé ostatních modulů mezitím čekají. |
| Nekooperující zápis do existujícího workspace mezi poslední kontrolou a přejmenováním | Omezení D4.5 a D4.6.3, beze změny. Patří do bezpečnostní kvalifikace SPB-08. |
| Mapovaná síťová jednotka, NAS/SMB, synchronizované složky | Neověřeno na skutečném úložišti. Mapovaná jednotka jen syntetickým záznamem tabulky zařízení v D4.4.2. Patří do SPB-08. |
| Symbolický odkaz | Ověřeno v D4.7. Skutečný souborový symbolický odkaz vznikl bez `SKIP` a identita přes handle ho vyřešila na tentýž soubor jako přímou cestu ve třech bězích `--settings-xml-live-validation`. |
| Nedostatek místa | `SQLITE_FULL` při návratu katalogu je skutečné (`max_page_count`, D4.6.2). `ERROR_DISK_FULL` souborových návratů a žurnálu (D4.6.3) a SQLite 1546 (D4.6.1) jsou injektované. Skutečně plný svazek se neověřil. |
| SSD, síťové úložiště, jiný hardware | Měřilo se jen na HDD tohoto počítače. |
| Dvě dávná neobjasněná `Blocked` (D4.1), ESET jako neprokázaný původce, přechodné odmítnutí přejmenování staging→pending (D4.4.3, ohraničené opakování ~315 ms, selhání před publikací) | Beze změny, bez nového výskytu v D4.7. |

##### Akceptační kritéria D4.1–D4.7

| Blok | Kritérium | Stav | Důkaz |
|---|---|---|---|
| D4.1 | Diagnostika `WriteFailure` a `SqliteCrash`, audit zapisujících cest, kontrakt zamykání | Splněno, dvě dávná `Blocked` neobjasněná | „Implementace SPB-07D.4.1“, `11a0841` |
| D4.2 | Starší sestavení v15 odmítne, audit zápisů, značka, pád během migrace | Splněno, v D4.7 nově se skutečným starším vydáním | `d42` 13/13, „Ověření D4.2“, D4.7 |
| D4.3 | Nedostatek místa před první publikací, kopie s původní revizí, poškozená kopie blokuje | Splněno, odhad doložen na 2,4 GB; retence kopií jen návrh | „Ověření D4.3“, D4.7 N5 |
| D4.4.1 | Pozastavení a ochrana generací přežijí restart a údržbu | Splněno | `d441`, „Dokončení SPB-07D.4.4.1“ |
| D4.4.2 | Odmítnutí neplatného kandidáta, živého kontextu a přesměrovaných cest | Splněno, symbolický odkaz v D4.7 skutečně, mapovaná jednotka jen synteticky | `--settings-xml-live-validation`, „Ověření a omezení D4.4.2“ |
| D4.4.3 | Transakční aplikace, `ExpectedRevision` = skutečná revize, pád před a po COMMIT | Splněno, náklady dvojí aplikace změřené | `--settings-xml-catalog-apply`, D4.7 N6 |
| D4.4.4 | Chybějící katalog, `absent`, souběžná publikace, pád kolem publikace | Splněno | `--settings-xml-catalog-publish` |
| D4.5 | Zastaralý zápis nic nepřepíše, oprávnění jen v nezměněném kontextu, 512 KiB | Splněno, okno nekooperujícího zápisu zůstává | `--settings-xml-workspace-apply`, „Ověření D4.5“ |
| D4.6.1–D4.6.3 | Rollback, idempotentní zotavení, přechodná chyba nevede k `Blocked`, pády | Splněno, část nedostatku místa jen injektovaná | `--settings-xml-catalog-rollback`, `--settings-xml-file-rollback` |
| D4.7 | Integrační průchod obálka → aplikace → rollback na velkém katalogu, rozpočty času a paměti, rozhodnutí o indexu, starší vydání | Splněno po opravě N1 | `--settings-xml-qualification` 6/6, tato část |

##### Doporučení pro D4

**GO** pro uzavření datové etapy D4 a zahájení D5 po společném review, za těchto podmínek:

1. Oprava N1 se přijme jako součást D4.
2. Rozhodnutí o N2 (zúžení závěrečné kontroly migrace a průběh migrace) padne před produkční aktivací migrace v D5.
3. Omezení N3, kvalifikace skutečných úložišť a nekooperující zápis patří do SPB-08.

Bez opravy N1 by platilo NO-GO, protože obnovu velkého katalogu nešlo provést.

##### Ověření D4.7

- **Build.** Uzamčený Release build celého řešení prošel s 0 chybami a 0 varováními. Příkaz byl `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-07d47/build`. Starší vydání se sestavilo z `git archive 63c2e67` do `artifacts/spb-07d47/legacy-bin`.
- **Nová kvalifikace.** `--settings-xml-qualification --reuse` prošla 6/6 po opravě. Výchozí běh před opravou skončil 3/5 se dvěma selháními `XmlBackupReadDeadline`.
- **Starší vydání.** `RadimHub.XmlFeeds.Tests d42` se starším vydáním prošla 13/13, dvakrát.
- **Regrese.** Byly cíleny na všechny konzumenty změněného snímku a na celou XML datovou vrstvu D4:
  - `--settings-xml-export` 12/12;
  - `--settings-xml-restore` 62/62;
  - `--settings-xml-catalog-apply` 9/9;
  - `--settings-xml-catalog-publish` 6/6;
  - `--settings-xml-workspace-apply` 7/7;
  - `--settings-xml-catalog-rollback` 8/8;
  - `--settings-xml-file-rollback` 12/12;
  - `d441` 6/6;
  - `--settings-xml-live-validation` 6/7 v prvním běhu, potom 7/7 dvakrát celá sada a 1/1 dvakrát samostatný krok.
- **Známé přerušované selhání.** Krok „a remote or unavailable path gains no approval“ jednou neprošel kontrolou přemapovaných cest kandidáta (`XmlRestoreLiveTests.cs:251`). Změna D4.7 se kroku dotýká jen ve čtení snímku zdrojového katalogu pro export. Nová kontrola čtení buď odmítne výjimkou, nebo vrátí stejná data. Odlišné cesty kandidáta proto způsobit nemůže. Příčina zůstává neznámá a eviduje se jako známé nesouvisející přerušované selhání. Podle review D4 se příčina a bezpečnostní dopad prověří před produkční aktivací (D5.5).
- **Neprovedené testy.**
  - `RadimHub.Restore.Tests`, Kalendář, Rozcestník, Image Converter, Shell, UI a vizuální kontrola. Sdílený koordinátor, jeho kontrakt ani UI se nemění. Změna se týká jen čtecího snímku XML katalogu a testů.
  - Katalogové sady `c1`, `d1`, `updates`, `index`, `check` a benchmarky XML indexu. Otevření katalogu, zápisy, indexace ani retence se nemění.
  - Úplná regresní sada RadimHubu. Plán D4 ji uváděl „před dokončením D4“, ale podle pravidel rozsahu testování a zadání D4.7 se volily cílené regrese omezené na skutečně dotčené cesty. Úplná sada patří před sloučení a vydání (SPB-08), o případném dřívějším spuštění rozhodne společné review D4.

#### Uzavření D4 po review (5. 12. 2026)

Uživatel prošel commit `1197c88`, opravu `CatalogBackupRead.cs`, test rozsahu kontrol integrity a kvalifikační dokumentaci. Datovou etapu D4 uzavřel s rozhodnutím **GO**.

- **N1:** oprava rozsahu kontrol snímku je přijatá.
- **N2:** před produkční aktivací migrace v D5 se prověří odstranění skutečně nadbytečných kontrol. Úplné ověření zdroje, ochranná kopie a bezpečnostní záruky migrace zůstávají.
- **N3:** dlouhé ověřovací otevření katalogu nesmí blokovat UI. Výkon se dořeší při kvalifikaci.
- **N4:** nový index podle revize se nepřidává.
- **N5:** kapacitní odhady jsou přijaté. Eviduje se také potřeba dočasných souborů SQLite na systémovém svazku (`TMP`) a jejich bezpečné selhání při nedostatku místa. Kvalifikace patří do SPB-08.
- **N6:** zůstává zkušební i skutečná aplikace katalogu.
- **Terminologie:** `quick_check` je strukturální kontrola b-stromů bez porovnání obsahu indexů s tabulkami. `integrity_check` je úplná kontrola včetně tohoto porovnání a omezení. Dokument je dál rozlišuje: otevření katalogu a zdroj migrace používají `quick_check` a FK, ochranné kopie `integrity_check` a FK.
- **Úplná regresní sada** se přesouvá do SPB-08 před sloučením.
- **Knihovna obnovy.** Po review proběhlo nové cílené ověření sdílené knihovny: `RadimHub.Restore.Tests` 31/31 nad sestavením `artifacts/spb-07d47/build`. Log je v `artifacts/spb-07d47/reg-restore-library.log`.
- **Přerušované selhání** kroku „a remote or unavailable path gains no approval“ (`XmlRestoreLiveTests.cs:251`) se nepovažuje za vyřešené. Před produkční aktivací je nutné prověřit jeho příčinu a bezpečnostní dopad. Vyřešeno v D5.5: chyba testu bez bezpečnostního dopadu, viz „D5.5: rozbor přerušovaného selhání, build a předání“.

#### Schválené zadání SPB-07D.5 (5. 12. 2026)

Výchozí commit je `1197c88` na větvi `feature/settings-profiles-backup`. D5 řeší životní cyklus XML modulu podle schválené specifikace (části „Zapisující cesta“, „Bloky a rozhodnutí k review“ a „Kontrakt zamykání“). Před implementací proběhne kontrola nezbytnosti práce. Využijí se existující `TaskService`, `RestoreCoordinator`, koordinační zámky a mechanismy pozastavení.

Zaměření:

1. uzavření příjmu nových operací před obnovou;
2. bezpečné dokončení nebo zrušení probíhajících operací;
3. zastavení plánovače a sledování zdrojů;
4. uvolnění pinů, databázových spojení a pracovních souborů;
5. ochrana proti opožděným zápisům a automatickému ukládání ze staré instance;
6. bezpečná inicializace modulu po ověřeném rollbacku;
7. zabránění obnovení staré instance po úspěšné obnově nebo při `Blocked` či `Deferred`;
8. asynchronní otevírání velkých katalogů a informování uživatele o průběhu migrace;
9. zachování bezpečnostních záruk při případné optimalizaci migrace.

Pravidla a hranice:

- U dlouhé migrace se zobrazují skutečné fáze, ne vymyšlený procentuální průběh. Bezpečnost se neoslabuje kvůli rychlosti.
- Skutečná síťová úložiště, plný fyzický disk, další hardwarové konfigurace a zbývající bezpečnostní omezení se evidují pro SPB-08. Nekvalifikovaná prostředí se automaticky nepovažují za podporovaná.
- Po dokončení D5 proběhnou cílené testy, dotčené regrese a uzamčený Release build. Následuje aktualizace dokumentace, commit a push do `feature/settings-profiles-backup`.
- SPB-07E začne po společném review D5. `main`, verze komponent, `artifacts/current` a větev `docs/roadmap-v3` se nemění.
- Hlavním integračním milníkem zůstává dokončení SPB-08, kompletní nezávislé review a schválený merge.

##### Kontrola nezbytnosti D5

Audit stavu na `1197c88`. Produkční Shell dál nepoužívá `HubComponents`, `RecoveryLifecycle` ani zmrazení modulů. Zapojení do produkce patří do SPB-07E.

| Požadavek | Existující mechanismus | Mezera | Práce v D5 |
|---|---|---|---|
| 1. Uzavření příjmu | `ExplorerOperations` odmítne práci po zrušení životnosti. `TaskService.PauseModules` odmítne nové úlohy komponenty. | Modul nemá vstup pro obnovu. `ExplorerWorkspace.StopAsync` je jednosměrné ukončení aplikace. | `XmlFeedExplorerModule.TryFreezeForRestore` uzavře příjem stejnou cestou jako ukončení a zobrazí uzavřený stav modulu. |
| 2. Dokončení a zrušení | `StopCoreAsync` čeká na čtení, sekce, otevírání, plánovač a ukládání. `UpdateScheduler.StopAsync` zruší frontu a zapíše zrušené pokusy. | `RecoveryLifecycle.ApplyAsync` čeká jen na úlohy `TaskService`. Konzument plánovače, časovač a watchery mezi ně nepatří. | Zmrazení vrací `Drained`. `RecoveryLifecycle` na něj čeká se stejným časovým limitem jako na úlohy. Selhání nebo vypršení limitu obnovu nepoužije. |
| 3. Plánovač a watchery | `UpdateScheduler.Close` uvolní watchery, handle `feed.db` a `updates.lock`. Koordinátor bez čekání získá tři koordinační zámky XML. | Žádná. | Použít beze změny. Test dokládá vypuštění volnými koordinačními zámky. |
| 4. Piny, spojení, soubory | Zastavení vyhledávání a analýz uvolní piny. Spojení SQLite nepoužívají pool. Pracovní soubory zotavuje příští otevření. | Chybí důkaz po vypuštění. | Test: žádný pin, výhradně otevíratelné soubory modulu, volné koordinační zámky. |
| 5. Opožděné zápisy | `DocumentFile` s revizí odmítne zastaralý zápis workspace. | `StopCoreAsync` může workspace uložit po obnově. Stará instance katalogu zůstává použitelná. | Odložené uložení se při zmrazení dokončí před vypuštěním. Koordinátor pak změněný originál odmítne. Po vypuštění se úložiště nastavení i instance katalogu vyřadí. |
| 6. Inicializace po rollbacku | Žádná, ukončení je jednosměrné. | Modul by zůstal zavřený až do restartu. | Uvolnění zmrazení vytvoří novou instanci pracovní plochy. Ta znovu ověří katalog, zotaví práci, otevře plánovač a načte workspace. `RecoveryLifecycle` nejdřív obnoví příjem úloh a až potom uvolní editory. |
| 7. Bez obnovení po `Committed`, `Blocked`, `Deferred` | `RecoveryLifecycle` v těchto stavech zmrazení drží do zavření bez ukládání. | Modul nesmí znovu otevřít katalog ani uložit. | Držené zmrazení nechá modul uzavřený. Ukončení aplikace pak nic nezapíše. |
| 8. Otevírání a průběh migrace | Otevření běží v úloze `TaskService` mimo UI vlákno, modul ukazuje „Otevírání katalogu…“. | Fáze nejsou vidět. Migrace v15 v modulu chybí (produkce zůstává na v14). Otevření nejde zrušit. | Fáze z otevření a migrace (skutečné kroky, bez procent). Volitelná migrace pod bránou s kopií v `Recovery/catalog-migration`. Zrušení na bezpečných hranicích. |
| 9. Optimalizace migrace (N2) | Úplná kontrola zdroje a kopie. | Závěrečný `quick_check` a FK celé DB po vytvoření značky stojí na 2,4 GB asi 46 s. | Zúžit jen závěrečnou kontrolu na čtyři nové tabulky. Úplná kontrola zdroje a kopie zůstává. |
| Registrace (specifikace D5) | Adaptér, plánovač a cíle existují (`XmlFeedExplorerRestore.Create`). | Nejsou v `HubComponents`. | Poskytovatel XML v `HubComponents` s `ProtectedRoots`. Náhled se sekcemi kandidáta. |

**Mimo D5, k rozhodnutí v review: běžné zápisy katalogu pod globální bránou.** `RestoreGate.EnterWriter` nečeká. Dávky indexu, pokusy, piny a údržba by se náhodně srážely se zápisy ostatních modulů. Bezpečnost obnovy v D5 zajišťují uzavření příjmu, vypuštění, koordinační zámky a vyřazení staré instance, jak předepisuje bod 4 kontraktu zamykání. Navrhuji zapojit běžné zápisy katalogu a workspace do brány v SPB-07E, s omezeným čekáním a spolu s produkčním předáním brány ostatním modulům.

##### Rozdělení D5

| Blok | Obsah |
|---|---|
| D5.1 | Záznam review D4, zadání a kontroly nezbytnosti. |
| D5.2 | Zmrazení, vypuštění, vyřazení a nové otevření modulu. Čekání `RecoveryLifecycle` na vypuštění. |
| D5.3 | Fáze otevírání a migrace, zrušení, volitelná migrace pod bránou a zúžení závěrečné kontroly (N2). |
| D5.4 | Registrace v `HubComponents` a náhled sekcí kandidáta. |
| D5.5 | Rozbor přerušovaného selhání přemapovaných cest. Závěrečné ověření, build a předání. |

##### Implementace D5.2

[Modul](../src/Modules/XmlFeedExplorer/XmlFeedExplorerModule.cs) · [Pracovní plocha](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) · [Nastavení](../src/Modules/XmlFeedExplorer/ExplorerSettings.cs) · [Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [Životní cyklus obnovy](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Čtení snímku](../src/Modules/XmlFeedExplorer/XmlFeedExplorerBackup.cs) · [Testy](../tests/RadimHub.Tests/XmlModuleLifecycleTests.cs)

- **Zmrazení.** `XmlFeedExplorerModule.TryFreezeForRestore` se volá na UI vlákně. Při otevřeném modálním okně vrátí `null` a nic nezmění, protože dialog modulu může držet neuloženou práci uživatele (mapovací editor, editory feedů a profilů). Modální dialog navíc blokuje hlavní okno, takže obnovu z Nastavení při něm spustit nejde. Jinak se aktuální instance hned uzavře a začne vypouštět.
- **Uzavření a vypuštění.** `ExplorerWorkspace.CloseForRestoreAsync` skryje obsah a zobrazí stav „XML Feed Explorer je uzavřený kvůli obnově dat a nic neukládá…“. Pak použije stávající ukončení `StopAsync`:
  - odložené uložení workspace se dokončí jako přijatá práce; koordinátor pak změněný originál odmítne;
  - životnost se zruší, takže `ExplorerOperations` nepřijme novou operaci;
  - doběhnou čtení, sekce (prohlížeč, mapování, vyhledávání s piny, analýzy) a rozběhnuté otevření katalogu;
  - `UpdateScheduler.StopAsync` zruší frontu, zapíše zrušené pokusy a uvolní watchery, handle `feed.db` a `updates.lock`.
- **Vyřazení.** Po skončení všech činností se úložiště nastavení (`ExplorerSettings.Retire`) i instance katalogu (`FeedCatalog.Retire`) vyřadí. Každá další relace staré instance, čtecí i zápisová, skončí `CatalogRetired` a uložení nastavení tiše nic neudělá. Platí to i pro běžné ukončení aplikace, kdy je vyřazení neškodné.
- **Čekání koordinátoru.** `IRestoreEditorFreeze.Drained` (výchozí hodnota je dokončená úloha) vrací vypuštění editorů. `RecoveryLifecycle.ApplyAsync` čeká na úlohy `TaskService` i na `Drained` pod jedním limitem. Selhání nebo vypršení limitu obnovu nepoužije, ještě než koordinátor sáhne na úložiště. Pořadí uvolnění se změnilo: nejdřív se obnoví příjem úloh a teprve potom se uvolní editory. Nově otevřená instance tak může spustit svou úlohu otevření.
- **Nové otevření.** Uvolnění zmrazení počká na dokončení vypuštění, i neúspěšného nebo opožděného, a vytvoří novou `ExplorerWorkspace`. Ta znovu ověří katalog, zotaví práci, otevře plánovač a načte workspace. Pokud stará instance byla právě zobrazená, modul přes `IModuleActivationSource` požádá Shell o nové zobrazení. Pokud Shell zobrazuje jinou obrazovku (typicky Nastavení), nová instance se otevře při příštím zobrazení modulu.
- **Bez obnovení.** Po `Committed`, `Blocked` a `Deferred` drží `RecoveryLifecycle` zmrazení až do zavření bez ukládání. Modul zůstane uzavřený a jeho ukončení nic nezapíše. Uvolnění zmrazení až po zahájeném ukončení novou instanci nevytvoří.
- **Oprava čtení snímku s otevřeným modulem.** Test odhalil, že náhled obnovy i export XML selhaly s chybou sdílení, kdykoli byl modul otevřený a zrovna neběželo žádné spojení SQLite. Plánovač drží handle `feed.db` s právem zápisu, takže studené čtení `immutable` nemohlo vyloučit zapisovatele. Dosavadní testy D2–D4 četly jen neotevřený modul. `ReadCatalog` nově při chybě sdílení 32 u studené cesty přečte snímek WAL v jedné čtecí transakci stejně jako čtenáři modulu. Read-only spojení přitom může založit chybějící `-wal` a `-shm`, které SQLite potřebuje. Katalog samotný nezapisuje, sidecary odstraní další zavření spojení modulu. Neotevřený modul se dál čte jako `immutable` bez nových souborů.

##### Ověření D5.2

- **Build.** Release sestavení dotčených projektů (`RadimHub.Tests`, `RadimHub.XmlFeeds.Tests` a jejich závislosti) do `artifacts/spb-07d5/build` v uzamčeném režimu prošlo bez chyb a varování. Uzamčený build celého řešení proběhne na konci D5.
- **Nová sada `--settings-xml-lifecycle` 6/6.** Běží ve skutečném Shellu s modulem nad katalogem v15 s historií, oběma cíli XML a `RecoveryLifecycle`:
  - **vypuštění:** po zmrazení je uložená čekající změna sekce, žádná úloha modulu neběží a watcher nevyvolává události. Změna sledovaného souboru nezaloží pokus. Pin vyhledávání (skutečný dotaz v sekci Vyhledávání) je uvolněný, koordinační zámky jdou získat bez čekání a každý soubor modulu jde otevřít výhradně. Stará instance odmítne novou operaci, katalog odpoví `CatalogRetired`, nastavení nic neuloží a ani ukončení modulu nezmění workspace;
  - **modální okno:** zmrazení odmítne a katalog, značka ani workspace se nezmění;
  - **`Committed`:** stará instance zůstane uzavřená a vyřazená, nevznikne nová úloha a úlohy modulu zůstanou pozastavené. Řízené zavření pro restart nezmění žádný soubor modulu. Nový proces obnovená data otevře;
  - **`RolledBack`** (injektované selhání aplikace workspace): vznikne nová instance přes úlohu modulu, otevře katalog a ten má původní obsahový otisk i bajty workspace;
  - **`Blocked`** (injektované selhání aplikace i návratu): modul zůstane uzavřený, nevznikne práce, další obnova není dostupná a `EnterWriter` odmítá;
  - **pomalé vypuštění:** otevírání čekající na cizího zapisovatele nestihne limit 1 s, obnova skončí `TimeoutException` bez změny dat a evidence obnovy. Nová instance vznikne až po skončení starého otevírání.
- **Mutační kontrola.** Bez vyřazení instance selhaly kroky vypuštění a `Committed` („The old catalog instance still writes.“, „The old instance did not stay closed.“). Oprava čtení snímku se ověřila prvním během: bez ní plán s otevřeným modulem skončil chybou sdílení.
- **Regrese.** Dotčení konzumenti: `--settings-shell` 6/6, `--settings-integration` 12/12 (`RecoveryLifecycle`), `--settings-xml-export` 12/12 (čtení snímku), `RadimHub.XmlFeeds.Tests d42` 13/13 se starším vydáním (statický audit relací katalogu).
- **Známé nesouvisející selhání.** `--xml-feed-explorer-f1` skončila 2/5. Stejné tři kroky se stejnými hláškami selhaly i na sestavení `1197c88` bez změn D5 (`reg-d52-f1-baseline-1197c88.log`). Sada očekává text „Připravovaná funkce“ u sekce Mapování, která už je implementovaná, a dřívější rozměry navigace. Kroky otevírání bez blokování Shellu a ukončení během retence prošly.
- Logy jsou v `artifacts/spb-07d5/`.

##### Implementace D5.3

[Katalog](../src/RadimHub.XmlFeeds/Catalog.cs) · [Migrace](../src/RadimHub.XmlFeeds/CatalogMarker.cs) · [Kopie](../src/RadimHub.XmlFeeds/CatalogCopy.cs) · [Plánovač](../src/RadimHub.XmlFeeds/UpdateScheduler.cs) · [Pracovní plocha](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) · [Modul](../src/Modules/XmlFeedExplorer/XmlFeedExplorerModule.cs) · [Testy knihovny](../tests/RadimHub.XmlFeeds.Tests/CatalogMarkerChecks.cs) · [Testy modulu](../tests/RadimHub.Tests/XmlModuleOpenTests.cs)

- **Skutečné fáze otevírání.** Katalog hlásí začátek každého kroku: ověření, příprava nového katalogu, pět kroků převodu v14→v15, dokončení přerušené práce a údržba historie po jednotlivých feedech. Modul ukazuje název kroku, u převodu jeho pořadí („krok 2 z 5: vytváření ochranné kopie“) a od 2 s uplynulý čas. Procenta ani odhad zbývající doby neukazuje, protože doba převodu závisí hlavně na náhodném čtení disku (D4.7: 146–681 s na 2,4 GB). Text převodu říká, že může trvat několik minut a že původní katalog zůstává do dokončení beze změny.
- **Zrušení.** Tlačítko „Zrušit otevírání“ v oznámení. Ukončení aplikace a vypuštění před obnovou používají stejnou cestu.
  - Čtecí kontroly se přeruší okamžitě přes `sqlite3_interrupt`. Jde o `quick_check` a `foreign_key_check` při ověřovacím otevření, kontrolu zdroje a ověření ochranné kopie. Přerušená kontrola se hlásí jako zrušení, nikdy jako poškozený katalog.
  - Zápis kopie (`BackupDatabase`) a zápis značky se nepřerušují. Zrušení se projeví v nejbližším bezpečném bodě mezi kroky.
  - Posledním bezpečným bodem je konec závěrečné kontroly. Zrušení před ním vrátí transakci a smaže kopii, katalog tedy zůstane bajtově beze změny ve v14. Po commitu se převod už nevrací. Zrušení v pozdějším kroku pak ponechá platný katalog v15.
  - Zrušená úloha otevření skončí v `TaskService` stavem Zrušeno, ne chybou. Modul nabídne „Zkusit znovu“.
- **Volitelná migrace pod bránou.** Nový konstruktor `XmlFeedExplorerModule(enterWriter, migrationDirectory)` při otevření převede katalog v14 na v15 pod bránou zapisovatelů. Ochranná kopie vznikne v předaném adresáři, v produkci to bude `Recovery/catalog-migration`. Odmítnutá brána se oznámí srozumitelně („Převod katalogu nemohl začít…“) a katalog zůstane ve v14. Hlášky mají i nedostatek místa a neověřitelná kopie. Produkční Shell dál používá bezparametrický konstruktor a katalog zůstává ve v14. Zapojení patří do SPB-07E spolu s předáním brány.
- **Zúžení závěrečné kontroly (N2).**
  - **Co zůstává beze změny:**
    - úplná kontrola zdroje (`quick_check` a `foreign_key_check` celé DB) v zápisové transakci migrace;
    - úplné ověření kopie (SHA-256 před a po, `integrity_check`, cizí klíče, identita a obsahová projekce).
  - **Co se zúžilo:** závěrečná kontrola po vytvoření značky. Místo `quick_check` a `foreign_key_check` celé DB ověřuje jen to, co migrace změnila:
    - strukturu `sqlite_schema` a čtyř nových tabulek (`quick_check(tabulka)`);
    - jejich cizí klíče;
    - přesné definice bez indexů a triggerů;
    - jediný řádek značky `(1, null)`;
    - prázdný stav obnovy;
    - `user_version` 15.
  - **Proč je to bezpečné:** transakce drží zámek zápisu od úplné kontroly zdroje až do commitu, takže mezi kontrolou zdroje a commitem nemůže nic jiného zapsat. Ostatní stránky DB se tedy od úplné kontroly nezměnily.
  - **Co zúžení neodhalí:** chybu hardwaru na nezměněné stránce, která vznikne během těch několika minut. Takovou chybu najde nejbližší ověřovací otevření.
- **Uzavřený stav (oprava D5.2 z vizuální kontroly).** Při uzavření kvůli obnově se nově vypnou jen navigační položky a tlačítko výchozího rozložení. Předtím se vypínal celý postranní panel a titulek modulu byl v tmavém motivu téměř nečitelný.

##### Ověření D5.3

Výsledky jsou nově naměřené na sestavení D5.3.

- **Build.** Release sestavení `RadimHub.Tests`, `RadimHub.XmlFeeds.Tests` a jejich závislostí do `artifacts/spb-07d5/build` v uzamčeném režimu prošlo bez chyb a varování.
- **Knihovna, `RadimHub.XmlFeeds.Tests d42` 16/16** se starším vydáním. Tři kroky jsou nové:
  - **kroky a zrušení:** migrace hlásí pět kroků v pořadí. Zrušení v každém z nich skončí `OperationCanceledException` s v14, nezměněnými bajty i obsahem, uvolněnou branou a prázdným adresářem kopií. Nezrušená migrace má jednu kopii a v15. `UpdateScheduler.OpenAsync` hlásí ověření, dokončení práce a údržbu feedu 1 a 2 ze 2. Předem zrušené ověřovací otevření nic nezapíše;
  - **přerušení:** běžící dotaz se přeruší do 10 s a relace zůstane použitelná. Ověřovací otevření katalogu se 240 MB přítěže trvá 541 ms. Zrušené ve třetině skončí zrušením nejpozději za 187 ms, bez hlášení poškození a beze změny bajtů. Migrace zrušená během kontroly zdroje nechá v14 bez kopie (5/5);
  - **N2:** zúžená kontrola projde čerstvou migrací. Odmítne řádek stavu obnovy, ochranu bez generace, použitou značku, index na nové tabulce i poškozenou stránku nové tabulky.
- **Mutační kontroly.**
  - Bez `sqlite3_interrupt` selhal krok přerušení hláškou „endless read was not interrupted“.
  - Bez přerušení jen v ověřovacím otevření trvalo zrušené ověření 577 ms z 592 ms („no verification was interrupted while its checks ran“).
  - Zdrojový kód se po obou mutacích obnovil.
- **Modul, `--settings-xml-lifecycle` 10/10.** Kroky D5.2 6/6 jsou regrese po změně uzavřeného stavu. Kroky D5.3 4/4 běží ve skutečném Shellu nad katalogem v14:
  - **kroky a zrušení:** migrace běží mimo UI vlákno a drží bránu. UI odpoví do 1 s a navigace funguje. Oznámení ukazuje „krok 4 z 5: úprava katalogu“ a uplynulý čas. Po „Zrušit otevírání“ se ukáže rušení a tlačítko se vypne. Krok se dokončí a vrátí, katalog zůstane ve v14 se stejným obsahem a bez kopie. Úloha skončí stavem Zrušeno a „Zkusit znovu“ převede katalog na v15 s jednou kopií;
  - **zmrazení během migrace:** vypuštění čeká na běžící krok, který nejde přerušit. Pak migraci zruší v bezpečném bodě (v14, bez kopie, volná brána). Nová instance po uvolnění zmrazení převede katalog na v15;
  - **odmítnutá brána:** hláška „Převod katalogu nemohl začít…“, v14 beze změny. Po uvolnění brány převede „Zkusit znovu“ katalog na v15;
  - **geometrie a kontrast:** 112 rozvržení oznámení:
    - sedm stavů: ověření, krok převodu, údržba, rušení, zrušeno, odmítnutá brána a uzavření kvůli obnově;
    - logické měřítko 100, 125, 150 a 200 %, oba motivy, běžné a minimální okno.

    Text se nikde neořízne, tlačítka se vejdou a nepřekrývají text. Kontrast tlumeného, chybového i běžného textu na panelu oznámení je v obou motivech alespoň 4,5:1. Uzavřený stav po skutečném zmrazení má vypnuté příkazy a zapnutý postranní panel.
- **Vizuální kontrola.**
  - **Snímky:** v obou motivech v `artifacts/spb-07d5/screenshots/` (krok převodu, rušení, zrušeno, odmítnutá brána, údržba, minimální okno a uzavření kvůli obnově). Snímky jsem prohlédl.
  - **Nalezené a opravené chyby:**
    - zrušené otevření ukazovalo ve stavovém řádku Shellu „Chyba úlohy … The operation was canceled.“, teď ukazuje „Zrušeno“;
    - v uzavřeném stavu z D5.2 byl titulek modulu v tmavém motivu téměř nečitelný.
  - **Omezení:**
    - měřítko je logické (škálované ovládací prvky a písma), skutečný přechod DPI monitoru se neověřoval;
    - snímky `notice-*` ze zkoušky geometrie mají tlačítko zrušení vypnuté, protože stav se vkládá bez běžícího otevření. Zapnuté tlačítko je na snímku `open-migration-step`;
    - bílý vodorovný posuvník tabulky „Nedávné výsledky“ v tmavém motivu je dřívější stav mimo D5.
- **Měření N2 na katalogu 2,4 GB** (`--settings-xml-qualification --migration-n2`, místní HDD, logy `d53-n2-migration-*.log`). Dva čerstvě naplněné katalogy (2 424 336 384 a 2 424 520 704 bajtů):

  | Měření | Běh 1 | Běh 2 |
  |---|---|---|
  | Celá migrace | 243 s | 107 s |
  | Kontrola zdroje | 160 s | 16 s |
  | Záloha do kopie | 43 s | 55 s |
  | Ověření kopie | 39 s | 36 s |
  | Zúžená závěrečná kontrola a commit | 0,3 s | 0,1 s |

  Úplná závěrečná kontrola, kterou N2 odstranila, trvala v D4.7 ve stejném kroku 10,6 s, 46 s a 564 s. Ve druhém běhu se změřila znovu hned po migraci, s mezipamětí vytlačenou kopií: `quick_check` 741 s a `foreign_key_check` 4,6 s. Zúžená kontrola samotná trvala pod 1 ms. Kvalifikační katalog se po měření smazal.

  První běh skončil chybou testu. Kontrola výsledku přes čtení celé historie překročila limit čtení zálohy (`XmlBackupReadDeadline`). Migrace sama prošla, test nově ověřuje `user_version`.
- **Regrese dotčených konzumentů** (změna ověřovacího otevření, kopie a startu plánovače):
  - `d441` 6/6;
  - `e1` 3/3 (plánovač);
  - `--settings-xml-catalog-apply` 9/9;
  - `--settings-xml-catalog-rollback` 8/8 (kopie obnovy);
  - `--settings-xml-export` 12/12.
- **Neprovedeno.** Knihovna `RadimHub.Restore`, `RecoveryLifecycle` ani Shell se v D5.3 nezměnily, jejich sady jsem neopakoval. Úplná regresní sada patří do SPB-08.

##### Implementace D5.4

[Sekce náhledu](../src/Modules/XmlFeedExplorer/XmlRestorePreview.cs) · [Skladatel XML](../src/Modules/XmlFeedExplorer/XmlRestorePlan.cs) · [Kontrakt plánu](../src/RadimHub.Restore/ComponentRestorePlan.cs) · [Plánovač](../src/RadimHub.Restore/RestorePlanner.cs) · [Kompozice Shellu](../src/RadimHub.Shell/HubComponents.cs) · [Obnova v Nastavení](../src/RadimHub.Shell/UI/SettingsRestore.cs) · [Testy](../tests/RadimHub.Tests/XmlModuleOpenTests.cs)

- **Sekce náhledu.** Kontrakt `ComponentRestoreProjection` má volitelné `Sections`. Jde o pojmenované bloky `RestorePreviewSection(Title, Lines)` s tím, co kandidát dělá nad rámec změn položek. Sekce prochází přes `TargetPreview` do `ComponentPreview` a tento přenos je aditivní. Cíle bez sekcí a stávající konzumenti se nemění. Plánovač odmítne sekci bez titulku, s chybějícími nebo prázdnými řádky stejně jako jinou neplatnou projekci. Sekce jen popisují kandidáta, kterého váže potvrzení. Do potvrzovacího otisku nic nepřidávají a nemohou změnit aplikovaná data.
- **Sekce XML.** `XmlRestorePreview` je čte z projekcí, které skladatel stejně předává do dokumentu kandidáta, v jejich deterministickém pořadí. Prázdné sekce vynechá.
  - **Katalog:**
    - „Pořadí zdrojů“ (před → po, místní zdroje zachované za příchozími);
    - „Podmínky před použitím“ (doplnění zdroje, doklad akvizice, potvrzení revize, místní ověření, aktivace politiky);
    - „Odstranění“ s počty závislé místní historie;
    - „Ochrana historie“ (zneplatněná generace chráněná před retencí, uvolní ji jen uživatel);
    - „Změny cest“ (pravidlem nebo jednotlivě).
  - **Workspace:** „Resety předvoleb“ s neutrální hodnotou a „Schválení HTTP“ pro profily obrázků, které v tomto počítači potřebují nové schválení veřejného HTTP.
  - **Názvy:** položky se pojmenují z výsledného, místního a příchozího grafu. Zdroje se pojmenují druhem a umístěním, mapování a politiky podle feedu a revize podle čísla a mapování.
- **Nastavení.** `SettingsRestore` připojí za změny položek bloky „{komponenta} · {titulek}:“ s odrážkami. Pole náhledu, jeho výška a posuvník se nemění.
- **Registrace.** `HubComponents.Required` nově obsahuje `XmlFeedExplorer` mezi Image Converterem a Kalendářem. `XmlFeedExplorerComponentProvider` zaregistruje:
  - přenosnou zálohu modulu;
  - plánovač komponenty;
  - cíle katalogu a workspace v tomto pořadí;
  - chráněné kořeny RadimHubu, tedy hub, Shell, moduly a soubor Rozcestníku, ze stejné funkce `HubComponents.ProtectedRoots`.

  `XmlFeedExplorerRestore.Component` je veřejný vstup pro kompozici, interní `Create` zůstává pro testy. Produkční Shell kompozici zatím nepoužívá, aktivace patří do SPB-07E.
- **Rozhodnutí k review.**
  - **Export bez revize.** Kompozice registruje zálohu XML bez otisku revidovaného volného textu. Dokud katalog volný text obsahuje a uživatel ho v tomto počítači neschválil, export celé zálohy skončí `BackupExportException` s `XmlBackupReviewRequired`. Žádný soubor nevznikne a export tak selže uzavřeně.
  - **Výchozí výběr a SPB-07E.** XML je ve výchozím výběru, takže totéž platí pro plánované zálohy. Místní schválení a jeho UI patří do SPB-07E a před produkční aktivací je nutné je dodat nebo rozhodnout jiný výchozí výběr.

##### Ověření D5.4

Výsledky jsou nově naměřené na sestavení D5.4.

- **Build.** Release sestavení `RadimHub.Tests`, `RadimHub.Restore.Tests` a jejich závislostí do `artifacts/spb-07d5/build` v uzamčeném režimu prošlo bez chyb a varování.
- **`--settings-xml-lifecycle --open-only` 6/6.** Kroky D5.3 4/4 jsou regrese, kroky D5.4 2/2 jsou nové:
  - **sekce:** sloučení s převzatým feedem, novým zdrojem, aktivní generací a profilem obrázků ukáže pořadí zdrojů, podmínky, ochranu historie a schválení HTTP. Nahrazení ukáže odstranění, reset předvolby a změny cest přes plánovač koordinátoru. Pořadí sekcí je pevné, opakované složení dá stejné řádky a zablokovaný plán sekce nemá;
  - **registrace:** kompozice Shellu obsahuje XML ve výchozím výběru, `RecoveryLifecycle` se s ní spustí čistě a dovolí obnovu. Plán XML obsahuje oba cíle v pořadí. Zdroj uvnitř RadimHubu se odmítne konfliktem cesty a plánovač drží všechny chráněné kořeny. Export místního katalogu s neschváleným volným textem selže uzavřeně bez výstupního souboru.
- **`RadimHub.Restore.Tests` 32/32.** Sdílený kontrakt se změnil, proto běžela celá sada. Nový scénář `PreviewSections` ověřuje:
  - sekce dojdou k náhledu svého cíle v pořadí;
  - prázdný seznam se nepřenáší;
  - potvrzovací otisk se sekcemi nemění;
  - šest neplatných tvarů se odmítne.

  Bez nové validace scénář selhal („Expected InvalidDataException.“). Zdroj se poté obnovil ze zálohy.
- **`--settings-ui` 5/5** včetně obrazových důkazů. Náhled nahrazení v Nastavení ukazuje blok sekce testovacího cíle. Nový krok zachycuje náhled se sekcí ve 100, 125, 150 a 200 % logického měřítka, v obou motivech, v běžném i minimálním okně, s náhledem odrolovaným do výřezu stránky. Kontrola ověřuje, že pole náhledu leží celé ve výřezu stránky. Snímky jsou v `artifacts/spb-07d5/screenshots-d54/` a prohlédl jsem je. Text sekcí je v obou motivech čitelný a nic se neořezává. Barvy pole se nezměnily, takže kontrast zůstává stejný jako dřív.
- **Regrese konzumentů `HubComponents`:**
  - `--settings-rozcestnik` 14/14;
  - `--settings-imageconverter` 34/34;
  - `--settings-shell` 6/6;
  - `--settings-integration` 12/12;
  - `--settings-xml-restore` 62/62 (skladatel XML).

  V Rozcestníku nejdřív selhaly dva kroky kompozice, protože počítaly se šesti cíli a plánovač skládaly bez plánovačů komponent. XML cíle samostatné plánování záměrně odmítají (`XmlRestoreComponentPlan`). Test nově skládá plánovač stejně jako `RecoveryLifecycle` a počítá s osmi cíli.
- **Dřívější nález mimo D5.4.** Při 125 % a 150 % v minimálním okně a při 200 % zůstane stránka Obnova vyšší než pracovní plocha Nastavení a její spodek nejde odrolovat. `SettingsWorkspace` vkládá stránky do `TableLayoutPanel` s jediným řádkem `AutoSize`. Po logickém `Scale` a zmenšení okna se panel stránky nezmenší, například při 150 % zůstane 925 px proti 683 px dostupným. D5.4 rozvržení Nastavení nemění, pole náhledu má pevnou výšku a mění se jen jeho text. Test proto tento stav ohlásí řádkem `KNOWN pre-existing` a pro tyto kombinace uloží i snímek samotného pole (`*-preview.png`). Při 200 % v běžném okně je příčinou i okno větší než obrazovka. Ověření na skutečném DPI a případná oprava patří před produkční aktivaci obnovy v SPB-07E.
- **Neprovedeno.** Aplikace a rollback XML (`catalog-apply`, `catalog-rollback`, `workspace-apply`) jsem neopakoval. Bajty kandidáta se nezměnily, skladatel jen předává nové sekce.

##### D5.5: rozbor přerušovaného selhání, build a předání

- **Příčina selhání `UnavailablePath`** (`XmlRestoreLiveTests.cs:251`). Selhání je deterministické. Nastane vždy, když testovací proces běží z pracovního adresáře s malým písmenem jednotky, například `d:\Projects\RadimHub`, jak ho předávají PowerShell a VS Code. Na velké `D:` ho převádí jen část spouštěčů, například `cmd` a Git Bash, proto vypadalo jako přerušované.
  - `Env` zakládá kořen testu přes `Path.GetFullPath` z pracovního adresáře, takže `remapped` začíná `d:\`.
  - `WindowsAbsolutePath` kanonizuje písmeno jednotky na velké, takže přemapované cesty kandidáta začínají `D:\`.
  - Test porovnával řadinálně nekanonický prefix s kanonickým výsledkem.
- **Doklad.** Na stejném sestavení skončil test 6/7 s pracovním adresářem `d:\projects\radimhub` i jen `d:\Projects\RadimHub`. S `D:\Projects\RadimHub` prošel 7/7.
- **Bezpečnostní dopad: žádný.** Produkční cesta porovnává jen kanonické hodnoty:
  - `XmlRestorePaths.Remap` hledá prefix pravidla bez ohledu na velikost písmen nad kanonickými cestami;
  - `VerifyPaths` počítá očekávanou cestu stejnou funkcí `PathRemapper.Remap` jako plán;
  - shoda zdrojů pro duplicitní čtení používá kanonickou cestu a `OrdinalIgnoreCase`;
  - ochrana chráněných kořenů porovnává identitu handle a cesty bez ohledu na velikost písmen.

  Kandidát s velkým písmenem jednotky ukazuje na stejný svazek a stejný soubor. Žádné rozhodnutí o schválení ani ochraně na zápisu písmene nezávisí.
- **Oprava testu.** Test porovnává s kanonickým prefixem `new WindowsAbsolutePath(remapped).Value + "\"` a při selhání vypíše skutečné cesty. Jiný test se stejným vzorem jsem nenašel. Po opravě sada `--settings-xml-live-validation` prošla 7/7 s malým i velkým písmenem jednotky (`d55-live-lower.log`, `d55-live-upper.log`).
- **Uzamčený Release build celého řešení** `RadimHub.slnx` do `artifacts/spb-07d5/build` prošel bez chyb a varování (29 projektů, `d55-build.log`). Lock soubory se nezměnily.
- **Závěrečné ověření na finálním sestavení:** `--settings-xml-lifecycle` 12/12, tedy D5.2 6/6, D5.3 4/4 a D5.4 2/2 (`d55-lifecycle.log`). Ostatní výsledky D5 jsou z ověření D5.2–D5.4 a jejich kód se od té doby nezměnil. D5.5 změnila jen jeden test.
- **Záznamy pro SPB-08.** Neověřeno a nepovažuje se za podporované, dokud to kvalifikace neprokáže:
  - skutečná síťová úložiště (mapovaná jednotka, NAS/SMB, synchronizované složky). Mapovaná jednotka je ověřená jen syntetickým záznamem tabulky zařízení;
  - skutečně plný fyzický svazek během migrace, kopie obnovy a aplikace. Kapacita je ověřená jen podvrženými svazky a hranicemi odhadu;
  - další hardware: SSD, jiné řadiče a pomalejší nebo rychlejší disky. Měření N2 a D4.7 je z jednoho místního HDD;
  - N5: dočasné soubory SQLite na systémovém svazku (`TMP`) při kontrolách a migraci velkého katalogu a jejich bezpečné selhání při nedostatku místa;
  - skutečný přechod DPI mezi monitory. Rozvržení se ověřuje logickým měřítkem;
  - dlouhé držení brány zapisovatelů během migrace velkého katalogu (minuty na 2,4 GB). Ostatní zapisovatelé, kteří nečekají, mezitím selžou. Omezené čekání patří do SPB-07E;
  - zbývající bezpečnostní omezení: nekooperující zápis do workspace mezi poslední kontrolou a přejmenováním (D4.5, D4.6.3) a nepřerušitelný zápis kopie;
  - úplná regresní sada RadimHubu před sloučením.
- **Verze.** D5 nevydává žádnou komponentu a čísla verzí se nemění. Změny XML modulu, knihovny `RadimHub.XmlFeeds`, `RadimHub.Restore`, `RadimHub.Integration` a Shellu patří do nevydané obnovy XML v15. Produkční aktivace čeká na SPB-07E. Vydání se posoudí podle skutečných změn v SPB-08 a s integrací RH-050.

#### Uzavření SPB-07D a schválené zadání SPB-07E (5. 12. 2026)

Uživatel prošel změny D5 až po `aad8f69`, D5 schválil a uzavřel celou SPB-07D.

**Rozhodnutí z review D5:**

- Výchozí výběr záloh dál obsahuje všech pět komponent.
- Doplní se místní schválení volného textu XML navázané na existující otisk kontrolovaného obsahu (`XmlBackupReview.Fingerprint`). Automatické schválení ani tiché vynechání XML z úplné zálohy se nepřipouští.
- Plánovaná záloha potřebu schválení srozumitelně oznámí.
- Opraví se nedostupný spodek stránky Obnova při vysokém DPI a malém okně.
- Příčina selhání `UnavailablePath` je objasněná.
- Úplná regresní sada dál patří do SPB-08.

**Zadání SPB-07E – produkční integrace:**

1. **Kontrola nezbytnosti.** Adaptéry dat všech komponent existují a znovu se neimplementují. Etapa dodá chybějící produkční propojení v menších samostatně ověřitelných blocích.
2. **Produkční Shell:**
   - úplný registr všech pěti komponent;
   - startovní zotavení před otevřením editorů a produkční `RecoveryLifecycle`;
   - společná zapisovací brána pro všechny relevantní zapisovatele;
   - produkční správa nastavení a typovaných profilů;
   - ruční a plánované zálohy;
   - skutečné plánování, náhled, potvrzení a provedení obnovy;
   - zmrazení dotčených modulů, bezpečné vypuštění operací a ochrana neuložených konceptů;
   - řízený restart po úspěšné obnově bez přepsání obnovených dat starými instancemi.

   Pořadí po rollbacku: obnovit příjem úloh, uvolnit stav obnovy a inicializovat nové instance tak, aby nová instance nenarazila na aktivní blokaci zapisovatelů. Řídicí úloha obnovy nesmí při vypouštění ani ukončování čekat sama na sebe.
3. **Aktivace Synapse (XML Feed Explorer)** mechanismy D5:
   - asynchronní otevření;
   - migrace v14 → v15 s ověřenou ochrannou kopií;
   - pravdivé fáze;
   - omezené čekání zapisovatelů během dlouhé migrace;
   - zrušení v podporovaných fázích;
   - zmrazení a vyřazení staré instance.

   Bezpečnostní záruky zůstávají. Paralelní infrastruktura pro migraci ani životní cyklus nevznikne.
4. **Uživatelské rozhraní:**
   - oprava rolování stránky Obnova a dostupnost všech ovládacích prvků při 100, 125, 150 a 200 %;
   - místní schválení obsahu XML v přirozeném workflow zálohování. Uživatel se dozví, proč je schválení potřeba, jakého obsahu se týká a kdy je nutné nové schválení.

   Celkový redesign Shellu je samostatná etapa po RH-050.
5. **Akceptační scénáře:**
   - úplná záloha pěti komponent;
   - selektivní zálohy a obnovy, Merge a Replace;
   - skutečná obnova přes produkční UI;
   - shoda centrálních profilů s profily v modulu;
   - plánovaná záloha s platným i chybějícím schválením XML;
   - neuložené koncepty dotčených i nedotčených modulů;
   - výsledky `RolledBack`, `Committed`, `Deferred` a `Blocked`;
   - startovní zotavení a zákaz zápisů při nevyřešeném stavu;
   - řízený restart bez zastaralých zápisů;
   - dostupnost UI při vysokém DPI.

   Využije se existující testovací infrastruktura a dřívější výsledky, testy se volí podle dopadu změn.
6. **Předání.** Technická dokumentace, cílené testy, vizuální ověření, uzamčený Release build, commit a push do `feature/settings-profiles-backup`. `main`, verze, `artifacts/current` a `docs/roadmap-v3` se nemění. SPB-08 začne po společném review SPB-07E. Integračním milníkem zůstává dokončení SPB-08, úplná nezávislá revize RH-050, uživatelská akceptace a schválený merge.

##### Kontrola nezbytnosti SPB-07E

Audit stavu na `aad8f69`.

| Požadavek | Existuje | Mezera v produkci |
|---|---|---|
| Registr pěti komponent | `HubComponents.Providers` a `ComponentRegistry`, ověřené v testech. | `Program` registr nevytváří. Poskytovatel Image Converteru nesdílí instanci `ImageConverterServices` s modulem a centrální správou. |
| Startovní zotavení | `RecoveryStartup.Start`, `RecoveryLifecycle.RecoverBeforeEditors`. | `Program` volá jen `CheckInactiveProduction`, který při jakékoli evidenci zastaví start. Zotavení produkčních cílů neproběhne. |
| Společná brána | `RestoreGate`, volitelné `enterWriter` v `ShellSettingsStore`, `BackupScheduleStore`, `LinkStore`, `CalendarStore`, `ImageConverterServices` a migraci XML. | Produkce bránu nikomu nepředává. Běžné zápisy katalogu a workspace XML bránu nepoužívají. `EnterWriter` je výhradní a nečeká: dva souběžní zapisovatelé různých modulů se srazí a migrace drží bránu minuty. |
| Nastavení a profily | `SettingsWorkspace`, `SettingsProfiles`, rodina profilů Image Converteru sdílená s modulem (C3.3). | Profily fungují. Bez `SettingsAdapters` jsou ale stránky záloh a obnovy v produkci nedostupné. |
| Ruční a plánované zálohy | `BackupEngine`, `AutomaticBackups.RunIfDueAsync`, `BackupScheduleStore`, stránky záloh. | Stránka plánu neukládá konfiguraci do `BackupScheduleStore` a jen ručně „kontroluje termín“. Plánovač na pozadí neexistuje. |
| Schválení XML | `XmlFeedExplorerBackup.Review` (přesné bajty a seznam textů), `Create(directory, reviewedFingerprint)`. | Místní záznam schválení, UI ani oznámení plánované zálohy neexistují. Kompozice předává `null`, takže každá záloha s volným textem XML selže. |
| Plánování, náhled, potvrzení a provedení obnovy | `SettingsRestore`, `RestorePlanner`, sekce náhledu D5.4. | `SettingsRestore` volá přímo `RestoreCoordinator.Apply`. Obchází tak `RecoveryLifecycle.ApplyAsync`, tedy zmrazení, vypuštění, pozastavení úloh a stavy po výsledku. |
| Zmrazení a koncepty | `TryFreezeForRestore` v Rozcestníku, Image Converteru, Kalendáři i XML a `ShellSettingsStore.Retire`. | Produkční `IRestoreEditors` neexistuje, zmrazení skládají jen testovací hosté. Uživatel nemá vedení k vyřešení konceptu. |
| Řízený restart | `RecoveryLifecycle.CloseForRestartAsync`, zavření bez ukládání. | Shell neumí po `Committed` zavřít bez uložení a spustit novou instanci. Jedna instance aplikace (`IsSingleInstance`) by novou instanci předala staré. |
| Aktivace XML | `XmlFeedExplorerModule(enterWriter, migrationDirectory)`, fáze, zrušení, zmrazení (D5). | `Program` vytváří modul bez brány a bez migrace, produkce zůstává na v14. |
| Rolování stránky Obnova | — | Řádek `AutoSize` v `SettingsWorkspace` (nález D5.4). |

##### Návrh rozdělení SPB-07E k odsouhlasení

| Blok | Obsah | Cílené ověření |
|---|---|---|
| E1 | Záznam review D5, zadání, kontrola nezbytnosti a rozdělení. | Bez buildu. |
| E2 | Sdílené zapisovací pronájmy brány: zapisovatelé v procesu se nesrážejí, obnova je výhradní, omezené čekání zapisovatelů na výhradní fázi. Zápisy katalogu a workspace XML pod bránou. | `RadimHub.Restore.Tests`, sady zapisovatelů všech komponent, `d42`, `--settings-xml-lifecycle`. |
| E3 | Produkční kompozice a start: registr pěti komponent se sdílenými službami, startovní zotavení před editory, `RecoveryLifecycle`, předání brány všem zapisovatelům, aktivace migrace XML. Stav `Blocked` a `Deferred` při startu nepustí editory a srozumitelně ho oznámí. | Startovní scénáře v izolovaném kořeni, `--settings-integration`, `--settings-shell`. |
| E4 | Produkční obnova: `IRestoreEditors` Shellu (zmrazení jen dotčených modulů, vedení k vyřešení konceptu), `SettingsRestore` přes `RecoveryLifecycle.ApplyAsync`, pořadí po rollbacku, stavy `Committed`, `Blocked` a `Deferred`, řízený restart s novou instancí až po skončení staré. | Skutečný Shell: `RolledBack`, `Committed`, `Blocked`, `Deferred`, koncepty, restart. |
| E5 | Místní schválení XML a plánované zálohy: místní záznam schváleného otisku (neexportuje se), schválení v workflow ruční zálohy, uložení plánu do `BackupScheduleStore`, plánovač na pozadí respektující bránu a obnovu, oznámení chybějícího schválení. | Úplná a selektivní záloha, plán se schválením i bez něj, nové schválení po změně. |
| E6 | Oprava rolování Nastavení a kontrola dostupnosti všech ovládacích prvků stránek záloh a obnovy při 100–200 %, v obou motivech a v minimálním okně. | `--settings-ui` s geometrií a snímky. |
| E7 | Akceptační scénáře přes produkční UI, vizuální kontrola, uzamčený Release build, dokumentace a předání. | Akceptační sada podle bodu 5 a dotčené regrese. |

**Návrhy k rozhodnutí:**

1. **Sémantika brány (E2).** Doporučuji sdílené pronájmy zapisovatelů v procesu nad jedním držením `restore.lock` a výhradní vstup jen pro koordinátor obnovy. Migrace XML pak blokuje jen obnovu, ne ostatní moduly. Omezené čekání (řádově sekundy) platí pro zapisovatele během krátké výhradní fáze obnovy a pro obnovu čekající na doběhnutí zapisovatelů. Mezi procesy zůstává zámek výhradní, takže druhý proces se starším EXE selže uzavřeně.

   Alternativa je zachovat výhradní bránu a přidat jen omezené čekání. Dlouhá migrace by pak ostatní zápisy dál odmítala.
2. **Řízený restart (E4).** Doporučuji po `Committed` nabídnout „Restartovat RadimHub“: zavření bez ukládání a spuštění nové instance s parametrem, který počká na skončení staré a teprve pak převezme jedinou instanci. Alternativa je zavřít aplikaci a požádat uživatele o ruční spuštění.
3. **Schválení XML (E5).** Otisk váže přesné bajty přenosné konfigurace, protože revize zahrnuje každý řetězec. Nové schválení proto vyžaduje každá změna zálohované konfigurace XML, ne změny historie, indexů ani stažených dat. Záznam schválení zůstává místní v adresáři Shellu, nezálohuje se a neobnovuje.

**Schválená rozhodnutí k rozdělení (5. 12. 2026):** uživatel přijal všechna tři doporučení:

1. sdílené pronájmy zapisovatelů v procesu a výhradní vstup jen pro koordinátor, s omezeným čekáním;
2. automatický řízený restart s novou instancí až po skončení staré;
3. schválení XML vázané na otisk celé zálohované konfigurace a uložené jen místně.

Práce pokračuje bloky E2–E7 podle návrhu.

##### Implementace E2

[Brána](../src/RadimHub.Restore/RestoreGate.cs) · [Koordinátor](../src/RadimHub.Restore/RestoreCoordinator.cs) · [Životní cyklus](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Relace katalogu](../src/RadimHub.XmlFeeds/Catalog.cs) · [Workspace XML](../src/Modules/XmlFeedExplorer/ExplorerSettings.cs) · [Testy](../tests/RadimHub.Restore.Tests/Program.cs)

- **Sdílené pronájmy.** `RestoreGate.EnterWriter` je sdílený pronájem. Všechny instance brány nad stejným kořenem v jednom procesu sdílejí jedno držení `restore.lock` a počítadlo zapisovatelů. První zapisovatel zámek otevře a ověří evidenci obnovy, poslední ho zavře. Každý vstup dál odmítne existující `pending` nebo `active`. Zapisovatelé různých komponent ani dlouhá migrace XML se tak navzájem neodmítají. Mezi procesy zůstává zámek výhradní: proces se starším EXE nebo cizí handle zámku odmítne zapisovatele i obnovu.
- **Výhradní vstup.** Interní `EnterExclusive` používají `RestoreCoordinator` (`Apply`, `Validate`, `Recover`) a inventura `RecoveryArtifacts`. Výhradní vstup čeká nejvýš `ExclusiveWait` (výchozí hodnota je 30 s), než doběhnou sdílení zapisovatelé, a pak obnovu odmítne bez změny dat. Čekající výhradní vstup má přednost před novými zapisovateli, takže ho souvislý proud zápisů nevyhladoví.
- **Omezené čekání zapisovatelů.** Zapisovatel, který přijde během výhradní fáze, čeká nejvýš `WriterWait` (výchozí hodnota je 5 s). Pak skončí `IOException` „Zápisy jsou dočasně zablokované obnovou dat.“. Během produkční obnovy odmítá zápisy dotčených i nedotčených komponent už `RecoveryLifecycle`, takže čekání na úrovni brány se týká krátkých výhradních fází (validace, inventura, startovní zotavení).
- **Řídicí tok nečeká sám na sebe.** Tok, který drží pronájem zapisovatele, vstoupí znovu bez čekání. Výhradní vstup ze stejného toku okamžitě odmítne (`RestoreGateSelfWait`). Příznak držení se přenáší přes `AsyncLocal`. Za vnořený vstup se počítá jen tehdy, když nějaký zapisovatel bránu skutečně drží, protože podřízená úloha může příznak zdědit po rodiči, který už pronájem uvolnil.
- **`RecoveryLifecycle.EnterWriter`** kontroluje stav před vstupem do brány i po něm. Omezené čekání tak nikdy neběží pod zámkem stavu. Obnova, která mezitím začne, uvidí pronájem a její výhradní vstup na něj počká.
- **Zápisy XML pod bránou.**
  - **Katalog:** každá zápisová transakce živého katalogu (`Session.Begin(write: true)`, tedy úpravy, pokusy, piny, dávky indexu a údržba) vstoupí do brány před zámkem SQLite a opustí ji při commitu, rollbacku nebo zavření relace. Katalog k tomu použije stejný vstup jako migrace (`CatalogUpgrade.EnterWriter`), žádná paralelní infrastruktura nevzniká.
  - **Workspace:** uložení `workspace.json` vstoupí do brány před zámkem dokumentu. Odmítnutí vrátí srozumitelnou hlášku a původní soubor zůstane.
  - **Výjimky:** čtecí transakce, relace koordinátoru, kopie a čtení zálohy bránu neberou. Katalog bez `CatalogUpgrade` (testy, nástroje) zůstává bez brány.
- **Testy přizpůsobené sémantice.** Testy, které obsazenou bránu simulovaly vlastním `EnterWriter`, drží nově výhradní vstup a jejich zapisovatelé mají krátké `WriterWait`. Kontroly „žádný zapisovatel bránu nedrží“ používají výhradní vstup s nulovým čekáním. Modelování koordinátoru také používá výhradní vstup. Interní členy brány nově vidí i `RadimHub.Kalendar.Tests`.

##### Ověření E2

Výsledky jsou nově naměřené na sestavení E2.

- **Build.** Uzamčený Release build celého řešení do `artifacts/spb-07e/build` prošel bez chyb a varování.
- **`RadimHub.Restore.Tests` 33/33.** Sdílený kontrakt brány se změnil, proto běžela celá sada. Nový scénář `SharedGate` ověřuje:
  - dva zapisovatelé přes různé instance brány drží jeden zámek a poslední ho uvolní;
  - vnořený vstup stejného toku nečeká a výhradní vstup z tohoto toku okamžitě odmítne;
  - výhradní vstup čeká na zapisovatele jiného toku, po limitu odmítne a po jeho odchodu vstoupí;
  - čekající výhradní vstup má přednost před novým zapisovatelem;
  - zapisovatel během výhradní fáze čeká svůj limit a odmítne. Zapisovatel, který přijde včas, vstoupí po jejím skončení;
  - cizí handle zámku, tedy simulace druhého procesu, odmítne zapisovatele i výhradní vstup.

  Scénář `Gate` nově drží zapisovatele v jiném toku a zvlášť ověřuje, že tok s pronájmem nemůže spustit obnovu.
- **Mutační kontroly.** Bez kontroly vlastního toku selhal `SharedGate` (obnova čekala na vlastní pronájem). Bez pronájmu v `Session.Begin` selhala `d42` („a write enters the gate: enter,exit“). Zdroje se poté obnovily ze zálohy.
- **Konzumenti brány a relací katalogu:**
  - `RadimHub.Kalendar.Tests --restore` 11/11;
  - `RadimHub.XmlFeeds.Tests d42` 16/16. Krok nového katalogu nově ověřuje, že zápis živého katalogu vstoupí do brány a čtení ani nové otevření ne;
  - `RadimHub.XmlFeeds.Tests e1` prošla (plánovač);
  - `--settings-shell` 6/6;
  - `--settings-integration` 12/12;
  - `--settings-rozcestnik` 14/14;
  - `--settings-imageconverter` 34/34;
  - `--settings-xml-lifecycle` 12/12. Během migrace výhradní vstup s nulovým čekáním odmítne a zapisovatel jiné komponenty projde;
  - `--settings-xml-catalog-apply` 9/9, `catalog-rollback` 8/8, `catalog-publish` 6/6, `file-rollback` 12/12, `workspace-apply` 7/7;
  - `--settings-xml-live-validation` 7/7;
  - `--settings-xml-restore` 62/62;
  - `--settings-xml-export` 12/12.

  Čtyři testy napoprvé selhaly, protože spoléhaly na dřívější výhradní `EnterWriter`: Rozcestník, validace, otevření XML a `d42`. Upravené testy prošly.
- **Neprovedeno.** E2 nemění UI, vizuální kontrola proto neproběhla. Produkční Shell bránu zatím nepředává, zapojení patří do E3.

##### Implementace E3

[Kompozice Shellu](../src/RadimHub.Shell/ShellComposition.cs) · [Start](../src/RadimHub.Shell/Program.cs) · [Testy](../tests/RadimHub.Tests/ShellCompositionTests.cs)

- **Produkční kompozice.** Novou třídu `ShellComposition` sestavuje Shell při startu v tomto pořadí:
  1. vytvoří datový kořen RadimHubu a soukromý kořen obnovy `Recovery` (`RestoreGate` ověří vlastníka, chráněná oprávnění a místní svazek);
  2. vytvoří `TaskService`, registr pěti komponent z `HubComponents.Providers` a `RecoveryLifecycle` s povolenou obnovou;
  3. spustí startovní zotavení `RecoveryStartup.Start`;
  4. teprve potom vzniknou sdílené služby Image Converteru, knihovna profilů, úložiště nastavení Shellu a moduly.
- **Jedna brána pro všechny zapisovatele.** Rozcestník, Kalendář, XML Feed Explorer (katalog, workspace a migrace), sdílené služby Image Converteru (modul i centrální správa profilů) a úložiště nastavení Shellu dostávají `RecoveryLifecycle.EnterWriter` nad stejnou bránou. Využívají tedy sdílené pronájmy z E2 a v nevyřešeném stavu je odmítne už stav životního cyklu.
- **Aktivace migrace XML.** Produkční modul XML dostává adresář migračních kopií `Recovery/catalog-migration`, který dědí soukromá oprávnění kořene obnovy. První otevření katalogu v14 v produkci spustí migraci D5.3 na v15 s ověřenou ochrannou kopií. Žádná paralelní infrastruktura nevznikla.
- **Stavy při startu:**
  - `Clean`: běžný start;
  - `RolledBack` a `Committed`: editory se otevřou a po zobrazení okna Shell oznámí výsledek dokončeného zotavení;
  - `Blocked` a `Deferred`: žádný editor ani úložiště nevznikne, Shell zobrazí vysvětlení a start ukončí. Evidence obnovy zůstane;
  - nepoužitelný kořen obnovy (cizí oprávnění, přesměrování, nemístní svazek): hlášení `Blocked` a ukončení bez editorů.

  Dříve `Program` volal jen `RecoveryStartup.CheckInactiveProduction`, který při jakékoli evidenci start zastavil, ale zotavení nespustil. Produkce tuto kontrolu už nepoužívá. Metoda zůstává pro `SettingsIntegrationTests`.
- **Změna chování.** Shell nově při prvním startu vytvoří soukromý adresář `Recovery` v datovém kořeni RadimHubu.
- **Mimo E3.** `SettingsAdapters` je v produkci dál `null`, stránky záloh a obnovy se proto zatím nezobrazují. Produkční `IRestoreEditors`, volání `ApplyAsync` a restart patří do E4, plánované zálohy a schválení XML do E5.

##### Ověření E3

Výsledky jsou nově naměřené na sestavení E3.

- **Build.** Uzamčený Release build celého řešení do `artifacts/spb-07e/build` prošel bez chyb a varování.
- **Nová sada `--settings-composition` 3/3** (izolovaný kořen, skutečný `MainForm` a produkční moduly):
  - **čistý start:**
    - výsledek `Clean`, editory povolené a obnova dostupná;
    - registr má výchozí výběr všech pěti komponent;
    - migrační kopie leží pod soukromým kořenem obnovy;
    - izolovaný Rozcestník nepřepadne na původní soubor;
    - host drží čtyři moduly;
    - otevření XML převede katalog v14 na v15 se stejným obsahem a jednou ověřenou kopií;
    - během výhradní fáze cizí instance brány se nastavení Shellu ani knihovna profilů Image Converteru nezapíšou, po jejím skončení se nastavení uloží;
  - **nevyřešená evidence:**
    - výsledek vyžaduje zotavení, editory i obnova jsou zakázané a hláška vysvětluje, že se editory neotevřely;
    - host nevznikne;
    - `EnterWriter`, nastavení Shellu ani knihovna profilů nic nezapíšou a evidence zůstane;
  - **nepoužitelný kořen obnovy** (předem vytvořený adresář se zděděnými oprávněními): start skončí výjimkou dřív, než vznikne jakékoli úložiště.
- **Mutační kontrola.** Úložiště nastavení bez brány způsobilo selhání dvou scénářů. Zdroj se poté obnovil a znovu sestavil.
- **Regrese dotčených konzumentů:**
  - `--settings-shell` 6/6;
  - `--settings-integration` 12/12;
  - `--settings-xml-lifecycle` 12/12;
  - `--settings-imageconverter` 34/34.
- **Rozsah.** E3 mění jen skládání Shellu a start. Knihovny, adaptéry a moduly zůstaly beze změny, další sady proto neběžely.
- **Neprovedeno.** Spuštění produkčního EXE nad skutečnými daty uživatele: start by provedl zotavení a migraci ostrého katalogu. Start přes produkční UI ověří E7. E3 nemění vzhled, vizuální kontrola proto neproběhla.

##### Implementace E4

[Editory obnovy a restart](../src/RadimHub.Shell/ShellRestore.cs) · [Kompozice](../src/RadimHub.Shell/ShellComposition.cs) · [Průvodce obnovou](../src/RadimHub.Shell/UI/SettingsRestore.cs) · [Životní cyklus](../src/RadimHub.Integration/RecoveryLifecycle.cs) · [Testy](../tests/RadimHub.Tests/ShellRestoreTests.cs)

- **Produkční obnova.** `ShellComposition.CreateShell` sestaví celý Shell: moduly, úložiště nastavení, editory obnovy a `SettingsAdapters` nad produkčním registrem. Stránky Zálohování jsou tím v produkci viditelné. Průvodce obnovou volá `RecoveryLifecycle.ApplyAsync` přes `SettingsRestoreRunner` v řídicí úloze `restore:control`, nikdy přímo `RestoreCoordinator`. Izolovaný testovací host používá `SettingsRestoreRunner.Direct`.
- **Zmrazení a koncepty (`ShellRestoreEditors`).**
  - Obnova zmrazí moduly, které mění: Rozcestník, Image Converter, XML Feed Explorer (zavření instance a vypuštění podle D5.2) a Kalendář.
  - Image Converter a Kalendář se zmrazí i tehdy, když obnova jejich data nemění. Commit restartuje celý RadimHub a jejich neuložený koncept by zanikl.
  - Modul, který se nemůže zmrazit bez ztráty práce, obnovu odmítne. Data zůstanou beze změny a průvodce, úloha i stavový řádek ukážou stejný text s návodem, co vyřešit (rozepsaná poznámka, dávka nebo export, otevřené okno XML). Už zmrazené moduly se uvolní.
  - Pracovní nastavení Image Converteru se uloží při přípravě náhledu, dokud jsou zápisy povolené (`ImageConverterModule.SaveDraftForRestore`). Náhled tak počítá s uloženým stavem a pozdější zmrazení nemá co ukládat.
  - Volání editorů běží na UI vlákně Shellu.
- **Pořadí po neprovedené obnově.** `ApplyAsync` nejdřív obnoví příjem úloh, pak uvolní stav obnovy pro zapisovatele a teprve potom uvolní editory. Znovu otevřený modul nebo nová instance XML tak hned zapisuje a nenarazí na končící blokaci. Dříve se editory uvolnily před stavem obnovy.
- **Výsledky obnovy:**
  - `RolledBack`, zrušení a odmítnutí: Shell pokračuje a moduly jsou uvolněné;
  - `Blocked` a `Deferred`: zápisy zůstanou zablokované, moduly zmrazené a úložiště nastavení vyřazené, takže zavření okna nic nezapíše ani nehlásí. Text vede k novému startu, kde proběhne startovní zotavení z E3;
  - `Committed`: řízený restart.
- **Řízený restart.**
  - Po skončení řídicí úlohy volá průvodce `CloseForRestartAsync`, takže zavření nečeká samo na sebe.
  - Editory vyřadí úložiště nastavení a `MainForm.CloseWithoutSavingAsync` zavře okno bez dotazu na koncept. Zastavené moduly nic neukládají a životní cyklus odmítá všechny zápisy.
  - Teprve po skončení smyčky zpráv spustí `Program` nástupce s `--after-restore <PID>`. Nástupce před převzetím jediné instance čeká nejvýš 60 s na skončení předchůdce; cizí nebo neexistující PID start nezdrží. Nepodaří-li se okno zavřít, průvodce to oznámí a zápisy zůstanou zablokované.
- **Automatické zálohy** mají v produkci zatím jen vyhrazený adresář `Backups/Automatic`. Uložení plánu, plánovač a schválení XML patří do E5. Úplná záloha s XML obsahujícím volný text bez schválení selže (`XmlBackupReviewRequired`).

##### Ověření E4

Výsledky jsou nově naměřené na sestavení E4.

- **Build.** Uzamčený Release build celého řešení prošel bez chyb a varování.
- **`--settings-composition` 9/9.** Tři scénáře E3 a šest nových scénářů přes skutečný Shell a Nastavení › Zálohování › Obnova v izolovaném kořeni:
  - **commit a restart:** Shell a Kalendář se obnoví, Shell se zavře a nástupce je vyžádán. Starší motiv, pozdější poznámka ani pracovní nastavení nedotčeného Image Converteru se po obnově nezapíšou. Náhled předtím uložil pracovní nastavení Image Converteru. Úložiště nastavení je vyřazené a další start je `Clean`;
  - **koncept nedotčeného modulu:** rozepsaná poznámka Kalendáře odmítne obnovu pouze Shellu, koncept i data zůstanou, úloha skončí jako zrušená se stejným textem a nic nezůstane zmrazené. Po zrušení konceptu proběhne nový pokus a commit;
  - **zamčené úložiště:** obnova se odmítne už při validaci, beze změny;
  - **`RolledBack`:** chyba po publikaci prvního úložiště (kontrolní bod koordinátoru) vrátí původní data. Kalendář i nastavení Shellu hned zapisují;
  - **`Blocked` a `Deferred`:** chyba i při návratu. Další obnova, zápisy, Kalendář a nastavení Shellu jsou zablokované a zavření okna nic nezapíše. Další start dokončí zotavení (`RolledBack`, původní data) před editory;
  - **nástupce:** čeká na skončení předchůdce, po limitu vrátí false a cizí nebo neplatné PID start nezdrží.
- **`--settings-integration` 13/13.** Nový scénář ověřuje, že uvolněný editor po neprovedené obnově hned zapisuje a spouští úlohy.
- **Mutační kontroly (všechny odhalené, zdroje obnovené):**
  - původní pořadí uvolnění;
  - Kalendář bez ochrany konceptu;
  - restart bez vyřazení úložiště nastavení. Napoprvé se projevilo jen modálním hlášením při zavření, proto test nově ověřuje vyřazení přímo;
  - náhled bez uložení konceptu Image Converteru.
- **Regrese dotčených konzumentů:**
  - `--settings-shell` 6/6;
  - `--settings-rozcestnik` 14/14;
  - `--settings-imageconverter` 34/34;
  - `--settings-xml-lifecycle` 12/12;
  - `RadimHub.Kalendar.Tests --restore` 11/11;
  - `--settings-ui` 5/5 se snímky;
  - `--review-ui` 6/6;
  - `--shell-ui` 12/13.
- **Opravené selhání.** `--settings-ui` napoprvé selhal, protože průvodce připojoval k výsledku návod a úloha ne. Teď sdílejí jeden text.
- **Známé nesouvisející selhání.** `--shell-ui` „card text, CTA and primary buttons retain readable contrast“ (Rozcestník, světlý motiv, hover, poměr 4,50 na hranici 4,5). E4 nemění karty, paletu ani kreslení a test vykresluje karty ve vlastním okně bez `MainForm`. Dál se nezkoumalo.
- **Vizuální kontrola.** Snímky zpráv průvodce v produkčním Shellu (odmítnutí, `RolledBack`, `Blocked`, `Deferred`) při 100 % v tmavém motivu: text se zalamuje a je čitelný, vstupy po zablokování jsou zašedlé a stavový řádek odpovídá průvodci. Snímky jsou v `artifacts/spb-07e/shots-e4/`. Kontrola 100–200 % v obou motivech a v minimálním okně patří k opravě rolování v E6.
- **Neprovedeno.** Skutečný restart produkčního EXE: jeho start by pracoval se skutečnými daty uživatele. Ověřeno je čekání nástupce a zavření bez zápisu; spuštění procesu (`ShellRestart.StartSuccessor`) ověří E7.
- **Pozorování pro E6 a E7.** Seznam komponent v průvodci obnovou ukazuje technická ID (`Kalendar`), ne české názvy.

##### Doplňující review E2–E4 a oprava N1

Uživatelka provedla statické review změn `aad8f69`..`1ff941b`.

- **Přijato:** architektura sdílených pronájmů, produkční kompozice, startovního zotavení a řízené obnovy.
- **Body review:**
  - N1 (P2) se řeší před pokračováním integrace;
  - N2 (P2, selhání spuštění nástupce) a N3 (P3, identita předchůdce včetně času vytvoření procesu) se uzavřou v E7 při kvalifikaci skutečného restartu;
  - pak pokračují E5–E7 podle plánu. Úplná regrese zůstává v SPB-08.

**N1 – rozbor.**
- **XML Feed Explorer.** `ApplyAsync` nastaví stav obnovy před zmrazením editorů. Zmrazení XML pak v `StopCoreAsync` spustí odložené uložení workspace. Brána ho odmítne a varování se při ukončování zahodí. Poslední změna nastavení pracovní plochy se tak potichu ztratila. Po odmítnutí, zrušení nebo rollbacku otevřela nová instance starší soubor. Mutace bez opravy to potvrdila (`RolledBack`, změna sekce ztracená).
- **Image Converter.** Změna pracovního nastavení mezi náhledem a potvrzením se neztrácela. Zmrazení ji nemohlo uložit, a proto obnovu odmítlo s návodem. Obnova ale nemohla proběhnout, dokud uživatel nepřipravil nový náhled.

**N1 – oprava.**
- **XML Feed Explorer:**
  - `ExplorerSettings` hlásí uložení odmítnuté bránou;
  - workspace takovou změnu drží jako neuloženou. Další uložení nebo běžné ukončení ji zopakuje;
  - nový `SaveDraftForRestoreAsync` uloží čekající změnu.
- **Zmrazení XML** odmítne obnovu jen tehdy, když změna čeká, ukládá se nebo byla odmítnuta a brána zápisy nepustí. Při povolených zápisech (D5.2) se čekající uložení dokončí ve vypuštění jako dosud.
- **Shell** volá uložení konceptů Image Converteru a XML před náhledem a znovu těsně před obnovou, dokud jsou zápisy povolené. Pokud tím změní úložiště zahrnuté v plánu, koordinátor zastaralý plán odmítne kontrolou revize („Vstup nebo úložiště se změnilo…“) a změna zůstane. Úložiště mimo plán obnova nemění a uložená změna přežije i restart.

[Workspace XML](../src/Modules/XmlFeedExplorer/ExplorerWorkspace.cs) · [Modul XML](../src/Modules/XmlFeedExplorer/XmlFeedExplorerModule.cs) · [Kompozice](../src/RadimHub.Shell/ShellComposition.cs) · [Průvodce obnovou](../src/RadimHub.Shell/UI/SettingsRestore.cs)

**Ověření N1 (nově naměřené):**
- **Build.** Uzamčený Release build celého řešení prošel bez chyb a varování.
- **`--settings-composition` 11/11.** Dva nové scénáře:
  - **čekající změna workspace XML:** během uzavřené brány zmrazení odmítne. Obnova s jinak platným plánem neztratí změnu a znovu otevřená instance ji čte;
  - **Image Converter:** změna po náhledu se při obnově jiné komponenty uloží a přežije restart. Při obnově Image Converteru vede k odmítnutí zastaralého plánu a změna zůstane.
- **Mutace:**
  - bez uložení před obnovou i bez ochrany zmrazení se změna XML ztratí (`RolledBack`), test selže;
  - bez uložení před obnovou samotná ochrana zmrazení obnovu odmítne s návodem a změnu zachová.
- **Regrese:**
  - `--settings-xml-lifecycle` 12/12. D5.2 zachovává dokončení čekajícího uložení při povolených zápisech;
  - `--settings-xml-workspace-apply` 7/7, `--settings-xml-file-rollback` 12/12, `--settings-xml-live-validation` 7/7;
  - `--settings-ui` 5/5.
- **Známé předchozí selhání.** `--xml-feed-explorer-f1` 1/5: výběr sekce, indikátor načítání, časový limit a ořez navigace při 100 %. Na zdrojích `1ff941b` bez změn N1 selhávají stejné čtyři testy se stejnými hláškami. Selhání nesouvisí s N1 a dál se nezkoumalo.

##### Implementace E5

- **Místní schválení XML.** Nový `XmlBackupApprovalStore` ukládá otisk přesně zkontrolovaného obsahu do `Shell/xml-backup-approval.json`. Zapisuje přes sdílenou bránu a neplatný nebo chybějící dokument znamená, že nic není schválené.
  - Export XML čte schválení při každém zachycení (`XmlFeedExplorerBackup.Create(directory, Func<string?>)`). Volný text se exportuje jen při shodě otisku.
  - Schválení nepatří k žádné komponentě zálohy. Shell zálohuje a obnovuje jen nastavení a plán záloh.
- **Ruční záloha.** Pokud je vybraný XML Feed Explorer, stránka zobrazí sekci „Schválení obsahu XML Feed Explorer“. Vysvětluje, proč je schválení potřeba (volný text v nešifrovaném souboru), že platí jen na tomto počítači, do zálohy se neukládá a každá změna konfigurace vyžaduje nové schválení.
  - „Zkontrolovat obsah XML“ vypíše položky volného textu.
  - „Schválit tento obsah“ uloží otisk zkontrolovaného snímku.
  - Bez schválení záloha jako celek nevznikne a stránka i stavový řádek řeknou proč. XML se nikdy tiše nevynechá. Výběr bez XML schválení nepotřebuje.
- **Automatické zálohy.** Produkční stránka načítá a ukládá místní plán (`BackupScheduleStore.SaveLocal`). Složku vybranou zde potvrzuje, složka z obnovené zálohy zůstává nepoužitá do uložení.
  - `ShellBackupScheduler` kontroluje termín 10 s po zobrazení Shellu a pak každých 15 minut. Používá novou kontrolu `AutomaticBackups.IsDue`, která nic nezapisuje, takže úloha vznikne jen při splatné záloze.
  - Během obnovy, po potvrzené obnově a při blokovaných zápisech se kontrola nespustí.
  - Pokud XML čeká na schválení, záloha nevznikne. Stavový řádek to oznámí jednou neúspěšnou úlohou pro každý čekající obsah a stránka zobrazuje trvalé upozornění s odkazem na Ruční zálohu. Po schválení upozornění zmizí.

[Plánovač a schválení](../src/RadimHub.Shell/ShellBackupScheduler.cs) · [Úložiště schválení](../src/RadimHub.Integration/XmlBackupApprovalStore.cs) · [Stránky záloh](../src/RadimHub.Shell/UI/SettingsBackups.cs)

##### Ověření E5 (nově naměřené)

- **Build.** Uzamčený Release build celého řešení prošel bez chyb a varování.
- **`--settings-composition` 15/15**, z toho čtyři nové scénáře E5:
  - ruční záloha všech pěti komponent: bez schválení odmítnutá s vysvětlením na stránce i ve stavovém řádku. Schválení je odmítnuté během výhradní fáze brány a pro neplatný otisk. Po kontrole a schválení vznikne záloha s pěti komponentami. Bez XML se sekce skryje a výběrová záloha schválení nepotřebuje;
  - schválení není v záloze. Změna konfigurace vyžaduje nové schválení a kontrola ukáže změněný text. Potvrzená obnova celé zálohy přes produkční UI soubor schválení nezmění. Po restartu se obnovený, dříve schválený obsah exportuje bez nového schválení;
  - plánovaná záloha: plán se uloží přes UI. Chybějící schválení nevytvoří zálohu, ohlásí se jednou (periodická kontrola ho neopakuje) a zobrazí upozornění. Po schválení vznikne záloha s pěti komponentami. Opakovaná kontrola před termínem nevytvoří úlohu ani soubor;
  - kontrola na pozadí po startu vytvoří splatnou zálohu. Během obnovy se nespustí.
- **`RadimHub.Backup.Tests` 12/12** včetně kontroly `IsDue`.
- **Mutace.** Odebrání jen jedné ze dvou podmínek obnovy test nezachytí, protože ji kryje druhá podmínka před spuštěním úlohy. Těchto pět mutací test zachytil:
  - poskytovatel ignoruje schválení;
  - stránka nevysvětlí odmítnutí;
  - periodická kontrola opakuje oznámení;
  - kontrola běží během obnovy (obě podmínky);
  - schválení obchází bránu.
- **Regrese:** `--settings-xml-export` 12/12, `--settings-shell` 6/6, `--review-ui` 6/6. `--settings-ui` 5/5 se snímky, ve dvou ze tří samostatných běhů.
- **Vizuální kontrola** v tmavém motivu při 100 %: čekající i schválený stav ruční zálohy a upozornění plánované zálohy. Oprava zdvojeného upozornění a zvýrazněný nadpis sekce. Snímky jsou v `artifacts/spb-07e/shots-e5/`. Oba motivy, DPI 125–200 % a minimální okno patří do E6.
- **Známé nesouvisející přerušované selhání.** `--settings-ui`, test „restore compatibility…“ („Replace did not preview removal“). Pomocná metoda `Plan` čeká na text stavu, který je zobrazený už před novým náhledem, a může tak skončit dřív. `SettingsRestore` ani syntetický host obnovy E5 nemění. Dál se nezkoumalo.
- **Nález pro E7.** Obnova XML nad katalogem v14 (modul se po aktualizaci ještě neotevřel a katalog nepřevedl) selže v preflightu (`XmlRestoreCatalogMarkerRequired`). Uživatel uvidí jen obecné „Obnovu nebylo možné zahájit“. Návrh: srozumitelná hláška s pokynem otevřít XML Feed Explorer, nebo převod před obnovou.
- **Omezení.** Kontrola zobrazuje položky s technickými názvy polí, například `xml.catalog.data.feeds[0].name`. Hodnoty jsou čitelné, popisky polí zůstávají technické.

##### Schválené doplnění E5 a zadání E6

- Prověřit probíhající automatickou i ruční zálohu při selektivní obnově mimo Shell. Záloha nesmí spojit data zachycená před obnovou a po ní. Případná oprava využije existující sdílený pronájem a výhradní přístup obnovy.
- Opravit spodní část průvodce obnovou při zmenšení okna. Ověřit rolování, dostupnost všech ovládacích prvků a potvrzení, klávesnici, fokus a čitelnost stavů včetně stránek ruční a automatické zálohy.
- Ověřit oba motivy v běžném i minimálním okně při 100, 125, 150 a 200 %, uložit snímky a uvést fyzické DPI a simulované měřítko zvlášť. Prověřit kontrast karty Rozcestníku před zaokrouhlením, používat uživatelské názvy komponent a odstranit závod při čekání na nový náhled v `--settings-ui`.
- Připravit uzamčený Release build a společné review E6. Schválené commity a push patří do stávající větve. E7 následuje po review.

##### Vypořádání souběhu E5

- Plánovač eviduje úlohu pod Shellem, zatímco selektivní obnova pozastavuje úlohy dotčených komponent. Dříve se mezi čtení dvou komponent zálohy mohl dostat výhradní vstup obnovy. Na stránce ruční zálohy brání souběžnému spuštění příznak obsazenosti, ochrana samotného exportu je však potřebná i při volání po jiném vstupu do obnovy.
- Produkční Shell předává motoru záloh existující pronájem `RecoveryLifecycle.EnterWriter`. Ruční i plánovaný export drží jeden sdílený pronájem od prvního čtení až po ověřenou místní publikaci. Plánovaná záloha v něm dokončí také evidenci a retenci. Externí kopie používá hotový ověřený soubor. Kontrola termínu a místní schválení nadále používají své stávající postupy.
- Nové scénáře zastavily ruční a plánovaný export po čtení skutečného snímku XML před čtením Kalendáře. Potvrdily držený systémový zámek, čekání selektivní obnovy Kalendáře a stav zálohy i živých dat po potvrzené obnově. `--settings-composition --only "a running"` prošel 2/2, `RadimHub.Backup.Tests` 12/12. Uzamčený Release build řešení prošel bez chyb a varování.
- Jde o zpřesnění koordinace v rozpracované integraci Shellu a knihovny záloh. Nové vydání se v tomto bloku nepřipravuje.

##### Implementace E6

- Obsah Nastavení a jeho navigace mají společný řádek omezený výškou pracovní plochy. Dlouhé stránky používají vlastní svislý posuv i po zmenšení okna. Odrolovat lze spodní akce obnovy, potvrzení plánu, řešení konfliktu a ovládání obou typů záloh.
- Ruční záloha, výběr pro obnovu, náhledy a konflikty používají názvy z metadat nainstalovaných modulů. Nastavení Shellu se zobrazuje jako „Nastavení RadimHubu“. Výběr, plán a záložní formát dál používají stabilní ID.
- Pomocná metoda `Plan` v `--settings-ui` čeká na novou změnu stavového textu vyvolanou právě spuštěným náhledem. Testy Nastavení běží ve standardní smyčce zpráv WinForms, aby se po modálních potvrzeních a změnách velikosti měřily aktuální rozměry nativních prvků.
- Světlá kresba a text akce Rozcestníku používají `#086D65` ze sdíleného profilu. Před opravou byla naměřena hodnota 4,4979497113485465 : 1 při najetí a 4,2511894059922097 : 1 při stisku. Test porovnává poměr přímo s 4,5 : 1 a sleduje běžný stav, najetí a stisk.

##### Ověření a podklady pro review E6

- `--settings-backup-ui` kontroluje skutečné stránky Shellu nad syntetickými daty. Ověřuje celý výřez přes nadřazené panely, dosažitelnost viditelných ovládacích prvků a stavových textů, kontrast popisků a fokus na koncových akcích. Matice kombinuje tři stránky, dva motivy a dvě velikosti. Obsahuje 48 kombinací simulovaného měřítka a 12 nativních kombinací.
- Nativní okno hlásilo **96 DPI** na jediném dostupném monitoru 2560 × 1440. Test simuloval 100, 125, 150 a 200 % změnou rozměrů a velikosti zděděného písma Nastavení. Windows i při simulaci hlásil 96 DPI, takže vlastní kreslení a nativní části Shellu stále vycházely ze skutečného DPI. Při simulovaných 200 % systém omezil běžné okno na 2360 × 1460 px. Nativní 120, 144 a 192 DPI a přesun mezi monitory zůstávají neověřené.
- Důkazy jsou v `artifacts/spb-07e/e6/shots/`. Přehledy kombinací pro jednotlivé stránky jsou v `artifacts/spb-07e/e6/visual-review/`. Samostatné snímky dokládají také horní a spodní část stránky, rozřešení konfliktu klávesnicí, zablokovanou a vrácenou obnovu a vykreslení karty Rozcestníku.
- Rozcestník po úpravě ve světlém motivu dosáhl 5,3016771792561999 : 1 v běžném stavu, 4,9487489008687513 : 1 při najetí a 4,6772574729345582 : 1 při stisku. Měření používá pixely vykresleného podkladu.
- Nově naměřené výsledky E6 zahrnují `--settings-ui` 5/5, `--settings-backup-ui` 1/1 (60 kombinací), `--shell-ui` 15/15 se snímky, cílený `--settings-composition` 10/10, cílený `--module-design` 6/6 a `--review-ui` 6/6. Test Nastavení zahrnuje Tab, šipku, Space, Enter, řešení konfliktu, potvrzení plánu a posuv Profilů po zmenšení. Produkční scénáře zahrnují ruční a plánované zálohy, jejich souběh se selektivní obnovou a stavy `Committed`, `RolledBack`, `Blocked` a `Deferred`.
- Uzamčený Release build celého řešení prošel s 0 chybami a 0 varováními. Místní kandidát `artifacts/spb-07e/e6/publish/RadimHub.Shell.exe` vznikl příkazem `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/spb-07e/e6 -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/spb-07e/e6/publish`. Balíček obsahuje také izolovaný worker pro Windows x64. Logy jsou v `artifacts/spb-07e/e6-*.log`. Na jiném počítači je pro nový build potřeba sestavení zopakovat.
- Rozsah regresí vychází ze změny rozložení Nastavení, jeho vstupů do záloh a obnovy a ze sdíleného barevného profilu Rozcestníku. Úplná regrese a známé scénáře `--xml-feed-explorer-f1` patří do SPB-08. Test startu a restartu distribuovaného EXE s izolovanými daty patří do E7.
- E6 je blok oprav Shellu a vizuálního profilu Rozcestníku v rozpracované integraci. Posouzení společného vydání Shellu, knihovny záloh a dotčených modulů navazuje na akceptaci RH-050.
- Pro společné review projít průvodce v minimálním okně a ověřit čitelnost spodních akcí, upozornění na neschválený obsah XML, nové názvy komponent a měření kontrastu karty. Po review navazuje E7 včetně výsledku selhání restartu, identity předchůdce a pokynu k migraci katalogu XML v14.

##### Schválené zadání a kontrola nezbytnosti E7

Uživatelka po review commitů `359c645` a `981b241` uzavřela připomínku E5 k souběhu a schválila E6. Schválila práci, commit a push E7 na pracovní větev. Následuje společné review celé SPB-07E před zahájením SPB-08.

| Oblast | Stav na `981b241` a rozsah E7 |
|---|---|
| Produkční registr, profily a zapisovací brána | E2–E3 a C3.3 už zapojují všech pět komponent, sdílené profily Image Converteru a společný životní cyklus. E7 ověří jejich použití při skutečném startu a obnově. |
| Ruční a plánované zálohy | E5 a její review ověřily výběr, schválení XML, plánování, evidenci, retenci a souběh s obnovou. E7 využije tyto výsledky a produkční stránky při akceptaci. |
| Plán, potvrzení, výsledky a koncepty | E4, N1 a E6 ověřily stavy, ochranu konceptů, zákaz zápisů, provedení plánu a klávesnici. E7 doplní porovnání obnovy a živých dat po skutečném restartu a využije dřívější cílené regrese. |
| N2 a N3 | Produkční požadavek na restart vzniká až po potvrzené obnově a ukončení editorů. Spuštění nemá obsluhu očekávaného selhání. Argument nástupce zatím obsahuje jen PID a při čekání se ověřuje název procesu. Doplní se hlášení a čas vytvoření. |
| Katalog XML v14 | Kontrola před vytvořením bodu návratu obnovu odmítá. E7 předá uživateli pokyn otevřít XML Feed Explorer a dokončit existující migraci. |
| Start a restart | Dřívější testy ověřily kompozici Shellu a čekání nástupce testovacími procesy. E7 ověří publikované produkční EXE nad izolovanými syntetickými daty včetně ověřitelného selhání spuštění nového procesu. |

Výstupem je akceptační přehled celé SPB-07E, výsledky skutečného startu a restartu, cílené testy, snímky změněných hlášení, uzamčený Release build, stav předání a doporučení GO/NO-GO. Vyšší nativní DPI, přesun mezi monitory, síťová úložiště, další kvalifikační body a úplná regrese patří do SPB-08.

##### Implementace E7

- **N2.** Po potvrzené obnově se starý Shell zavře bez uložení a pokusí se spustit novou instanci. Při chybě spuštění zůstane obnovený stav uložený a modální hlášení vyzve k ručnímu otevření RadimHubu. Ukončený životní cyklus znovu neotevírá editory ani zapisovače.
- **N3.** Nástupce obdrží PID a přesný čas vytvoření procesu z Windows. Čas ověří nad stejným procesním handlem, na kterém pak čeká před získáním jediné instance. Jiný čas znamená jiný proces i při shodě PID. Nedostupné ověření identity nebo vypršení limitu ukáže pokyn ke spuštění za chvíli.
- **XML v14.** Cíl katalogu vrací při kapacitní kontrole před přípravou bodu návratu typovanou chybu. Průvodce i historie úloh oznámí, že je potřeba otevřít XML Feed Explorer, počkat na dokončení standardní migrace a vytvořit nový náhled. Jiná závada markeru dál používá obecné hlášení bezpečného odmítnutí.
- **Izolace EXE.** Test používá existující mechanismus .NET startup hooků. Před produkčním startem předává v procesu typovanou hodnotu `HubPaths` a Shell pro izolovaný běh odvodí i soubor Rozcestníku z téhož kořene. Všechny scénáře spouštějí stejný distribuovaný Shell, načítají jeho skutečné registrované adaptéry a používají produkční běh `Program.Main`, jedinou instanci, startovní zotavení i spuštění nástupce. Při testu N2 Windows odmítne spustit dočasnou kopii apphostu s odepřeným oprávněním ke spuštění.

##### Akceptační přehled SPB-07E

| Kritérium | Důkaz |
|---|---|
| Produkční registr a životní cyklus všech pěti komponent | E3 ověřila přesný registr i bránu zapisovačů. E7 `replace` používá skutečný Shell a po restartu kontroluje motiv a plán Shellu, odkaz Rozcestníku, konfiguraci Image Converteru, skupinu XML a poznámku Kalendáře. |
| Společná zapisovací brána a konzistentní snímek | E2 ověřila sdílené pronájmy, jejich vypuštění a výhradní vstup. Review E5 přidalo obě situace souběhu se selektivní obnovou a uživatelka výsledky přijala. |
| Úplná a selektivní záloha | E5 doložila výchozí výběr pěti komponent, odmítnutí úplné zálohy bez souhlasu a selektivní zálohu bez XML. E7 `replace` vytváří přes produkční UI úplnou ruční zálohu, E7 `merge` selektivní ruční zálohu Kalendáře. |
| Ruční a plánované zálohy, místní schválení XML | E5 pokrývá schválení, opětovné schválení po změně, trvalé upozornění a start plánovače. E7 `replace` ukládá plán a vytváří úplnou plánovanou zálohu. Ověřuje zachování minulého místního schválení a načtení obnovou nahrazeného plánu i po výměně procesu. |
| Úplná obnova Replace a selektivní obnova Merge | E7 `replace` obnovuje celý výběr pěti komponent. E7 `merge` přidává poznámku z vybrané zálohy, zachovává místní poznámku a ověřuje nedotčené komponenty v novém procesu. |
| Centrální a místní profily a ochrana konceptů | Převzaté C3.3 a E3 sdílejí typovanou knihovnu Image Converteru s Nastavením. E4 a N1 pokrývají rozepsanou poznámku, odloženou změnu XML a zastaralý plán po změně dotčeného modulu. E7 `merge` kontroluje uložení a zachování konceptu Image Converteru mimo výběr obnovy. |
| Výsledky obnovy a zákaz zápisů | E4 pokrývá `Committed`, `RolledBack`, `Blocked` a `Deferred`, zákaz zápisů a znovuotevření po rollbacku. E7 doplňuje start přes skutečné EXE s platnou evidencí po nedokončené obnově a blokovaný start nad neúplnou evidencí. |
| Skutečný start, restart a ochrana před zastaralým zápisem | E7 `startup-recovery` vrátí původní data před otevřením editorů. E7 `replace` a `merge` ověřují jiný PID, argument s identitou předchůdce, ukončení starého procesu i hodnoty načtené automatickým nástupcem. Cílený test N3 ověřuje čekání při přesné shodě a modeluje opětovné použití PID s jiným časem. |
| Bezpečné selhání automatického restartu | E7 `restart-failure` potvrdí skutečnou obnovu, odepře spuštění nástupce, zkontroluje text hlášení a spustí původní distribuované EXE ručně nad tímtéž obnoveným stavem. |
| Odmítnutí obnovy XML v14 a následný postup | E7 `replace` zkontroluje hlášení i historii úloh, schéma a obsah katalogu po odmítnutí a nepřítomnost žurnálu. Běžné otevření modulu převede katalog s ochrannou kopií a stejným logickým obsahem. Nový náhled pak umožní obnovu. |
| Dostupnost UI, fokus a kontrast | Převzaté schválené měření E6 obsahuje 60 kombinací. E7 přidává živé snímky pokynu pro XML v14, dialogu selhání restartu a startovního zotavení. |

##### Výsledky a doporučení E7

- **Nově naměřeno na publikovaném Windows x64 EXE.** `--settings-published` prošel 5/5 nad pěti samostatnými syntetickými kořeny. Úplná obnova Replace a selektivní obnova Merge vedly ke dvěma skutečným automatickým restartům. Staré procesy zavřely Shell, nástupci načetli očekávaná data a následně se ukončili. Při vynuceném selhání vytvoření nástupce ukázal starý proces návod k ručnímu spuštění a ručně spuštěný Shell otevřel obnovenou poznámku. Zbylé dva scénáře ověřily návrat k původním datům před otevřením editorů a uzavřený start při neúplné evidenci.
- **Nově naměřené cílené regrese.** `--settings-composition` 4/4 (čistý start, blokovaný start, Deferred a identita předchůdce), `--settings-ui` 3/3 (kompatibilita a potvrzení, výsledky a klávesnice) a `--settings-xml-restore` 3/3 (v14, v15 a kapacitní kontrola markeru). Matice výše označuje důkazy převzaté z E1–E6. Nákladné benchmarky, pádové matice a úplná regrese se neopakovaly.
- **Build a podklady.** Uzamčený Release build celého řešení prošel s 0 chybami a 0 varováními. Kandidát Windows x64 je v `artifacts/spb-07e/e7/publish/RadimHub.Shell.exe`. Snímky jsou v `artifacts/spb-07e/e7/shots/`, logy v `artifacts/spb-07e/e7-*.log`. `e7-published.log` uvádí přesné kořeny jednotlivých scénářů. Podle scénáře v nich najdete potvrzení commitu obnovy, PID, argument nástupce nebo výsledná syntetická data.
- **Opakování.** Z kořene repozitáře sestavit pomocí `dotnet build RadimHub.slnx -c Release -p:RestoreLockedMode=true --artifacts-path artifacts/spb-07e/e7` a publikovat `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/spb-07e/e7 -p:RestoreLockedMode=true -o artifacts/spb-07e/e7/publish`. S volnou jedinou instancí Shellu spustit `artifacts/spb-07e/e7/bin/RadimHub.Tests/release/RadimHub.Tests.exe --settings-published artifacts/spb-07e/e7/publish/RadimHub.Shell.exe artifacts/spb-07e/e7/evidence`. Git přenáší kód a postup. Na jiném počítači je potřeba nové sestavení a měření.
- **Omezení.** Start, zotavení i restart byly měřeny nad izolovanými syntetickými daty na jednom místním Windows x64. Vyšší nativní DPI, přechod mezi monitory, skutečná síťová a synchronizovaná úložiště, další hardwarové konfigurace a úplná regrese patří do SPB-08. Známá selhání `--xml-feed-explorer-f1` zůstávají evidována podle N1.
- **Doporučení GO pro uzavření SPB-07E po společném review.** Produkční akceptační scénáře mají výsledek nebo převzatý důkaz ve výše uvedeném rozsahu. E7 opravuje integraci Shellu, XML Feed Exploreru a hostování izolovaného Rozcestníku v kandidátovi RH-050. Vydání komponent se posoudí po SPB-08 a finální akceptaci.

| Blok a závislosti | Implementace | Akceptační kritéria |
|---|---|---|
| **SPB-02** po review SPB-01 | Extrahovat úzkou technickou část bezpečného úložiště ze Shellu a Kalendáře. Doplnit očekávanou revizi, serializaci zápisů, ochranu prvního vytvoření, typované výsledky čtení, body napojení migrací a lokálních kopií. Rozcestník zachová vlastní protokol. | Schémata 1 a existující chování obou referenčních klientů jsou zachované. Neplatný, neznámý, zamčený či externě změněný soubor se nepřepíše. Dva současné kooperující zápisy z téže revize nemohou oba uspět. Závod při prvním vytvoření zachová cizí soubor. Při injekci chyby před publikací zůstane původní bajtový obsah. Migrační vstup bez ověřené kopie selže před zápisem. |
| **SPB-03** po SPB-02 | Dodat engine rodin profilů a typované adaptéry, perzistenci metadat výběru, pracovní koncept a individuální formát. Ověřit na modelovém klientovi a typech prvních modulů bez předčasného zapojení produkčního UI. | Vytvoření, přejmenování, duplikace, smazání, výchozí a poslední aktivní volba, pravidla kolizí a import/export procházejí cílenými testy. Pracovní koncept nepřepíše uložený profil. Souběžná změna z druhého klienta je vidět a neztratí se. Profil jedné rodiny nelze použít v jiné. |
| **SPB-04** po SPB-02/03 | Dodat registr, přenosnou obálku, validátor a zápis globálního JSON, výchozí výběr, selektivní export a správu plánovaných kopií včetně lokální retence a externí publikace. Použít smluvní adaptéry a syntetické payloady do integrace skutečných komponent. | Výstup je jeden ověřitelný soubor. Round-trip ponechá všechna podporovaná data, vynechaný adaptér se vůbec nečte, neznámá obálka či změněný obsah se odmítnou. Duplicity, limity, tajné hodnoty ve strukturovaných polích a kolize názvů jsou pokryté. Po úspěchu běží retence 10 jen nad evidovanými vlastními automatickými kopiemi, připnuté, ruční a cizí kopie se nedotknou. Nedostupný vnější cíl nebrání vytvoření lokální kopie. |
| **SPB-05** po SPB-04 | Dodat plán nahrazení/sloučení, konflikty, přemapování, bránu, žurnál, body návratu a startovní zotavení. Ověřit kombinaci více souborů a transakčního SQLite adaptéru. | Oba režimy respektují stejný výběr komponent, změna revize invaliduje náhled. Bez ověřeného bodu návratu nedojde k první publikaci. Blokující konflikt se nikdy tiše nepřepíše. Simulace chyb a ukončení procesu před a po každém zápisu záměru, commitu či rollbacku končí ověřeným výsledkem nebo blokovaným stavem s dostupnými kopiemi. Opakování zotavení je idempotentní. |
| **SPB-06** po SPB-03 až SPB-05 | Postavit obrazovku Shellu a napojit motiv a O aplikaci. Připravit centrální správu profilů, dialogy výběru, náhled a potvrzení, cestu zotavení a bezpečnou diagnostiku. Pro ověření složitých stavů lze použít adaptéry s testovacími daty. | Ozubené kolečko otevře plnohodnotné nastavení, přepnutí motivu se promítne stejně jako dnes, sekce a navigace fungují klávesnicí. V obou režimech je vidět výběr a přesný dopad, u konfliktu nebo obsazenosti lze pokračovat bezpečnou volbou. Důležité stavy projdou vizuální kontrolou ve světlém/tmavém motivu, v malém okně a v rozsahu DPI podle standardu. |
| **SPB-07** po SPB-06 | Zapojit adaptéry Shellu a všech čtyř modulů, lokální přepínače, skutečné verze dokumentů, migrace a restart/reload. XML adaptér implementuje logický výřez a transakční validaci celé definice, zohlední místní stav. Doplnit integrační příklad registrace nové komponenty v testu. | Výchozí export obsahuje všech pět komponent a respektuje vynechání. Ověřený round-trip každé komponenty na čistém kořeni plus selektivní obnova v obou režimech. Původní Rozcestník čte a zapisuje výsledné schéma 4 a zámek odmítne kolidujícího držitele. Kalendář nestratí poznámku, ID ani pořadí při nahrazení. XML obnoví graf s politikami, mapováním a klíči, bez převzetí místních důkazů a oprávnění. Převzaté profily se upravují z místního i centrálního UI v jediném úložišti. Řízené zavření po obnově nesmí zapsat původní stav. |
| **SPB-08** po SPB-07 | Kvalifikovat migrace, Windows x64, pád a obnovu, interoperabilitu, reálné NAS/SMB/synchronizační scénáře a přenos mezi oddělenými prostředími. Zaznamenat důkazy a omezení. Vyhodnotit vydání komponent podle skutečných změn. | Kvalifikační matice rozlišuje čerstvé výsledky a dřívější důkazy s doloženou použitelností. Prokazuje obnovu z pádu také po novém spuštění aplikace a chování při souběhu. Reálné ověření externích cílů uvádí konkrétní zkoušené konfigurace a neověřené případy. Známé příčiny selhání se evidují, související nevysvětlené selhání blokuje dokončení. Před finálním vydáním kompletní regrese. Lokální testovací Release sestavení při vyžádání patří do `artifacts/current/`. |

### Schválené zadání SPB-08

Uživatelka schválila E7 na `17cfc94`, uzavřela N2 a N3 i celou produkční integraci SPB-07E a schválila závěrečnou kvalifikaci RH-050. Kvalifikace zahrnuje úplnou funkční regresi všech modulů, společných knihoven, UI a životního cyklu, rozbor známé sady XML F1, provozní podmínky, souhrn bezpečnosti a integrity, distribuční kandidát Windows x64, návrh verzí a changelogů a doporučení pro finální akceptaci. Testy používají syntetická data. Nové měření i převzaté důkazy mají uvedený rozsah a omezení. Kvalifikační opravy vycházejí z prokázaných nálezů.

Práce je rozdělena na kontrolu nezbytnosti a regresi, vypořádání nálezů, provozní kvalifikaci a distribuční kandidát s podkladem pro nezávislé review. Commit a push jsou schválené na `feature/settings-profiles-backup`. Nezávislé review proti `main`, uživatelská akceptace a schválení vydání a merge navazují po této etapě.

#### Kontrola nezbytnosti a výsledky SPB-08

Úplný podklad pro nezávislé review je v [RH-050_QUALIFICATION.md](RH-050_QUALIFICATION.md). Obsahuje akceptační matici, regresi, nálezy, provozní kvalifikaci, bezpečnost, kandidáta, návrh verzí a doporučení.

- **Kontrola nezbytnosti.** Benchmarky, velký katalog 2,4 GB a pádové matice se neopakovaly. Algoritmy migrace, kopie a kontrol se od D5 nezměnily, výsledky D4.7 a D5.3 se proto převzaly. Úplná regrese a průchody XML v publikovaném EXE proběhly nově. Codex začal regresi souběžnými skupinami. Selhání z tohoto běhu se zopakovala postupně a samostatně.
- **Regrese.** Bez regrese větve. Produkční kód se nemění. Zastaralé testy byly upraveny tak, aby každý krok dál ověřoval původní záměr:
  - verze About čtená přes `ComponentVersion`;
  - povrch artworku podle baseline;
  - selektor profilu Image Converteru;
  - F1 podle schválených sekcí, fází otevírání, schématu 2 a posuvné navigace;
  - rezerva 1 TiB v `d1` závislá na prostředí;
  - reflexe konstruktoru a vyřazený katalog v průchodech F6, G45, G1 a G2.
- **Průchody XML.** Poprvé běží s izolovaným datovým kořenem, hook bez něj odmítne start. 24 z 27 prochází. F2, F3 a F31 ověřují UI, které `main` přepracoval před větví, a evidují se jako dluh.
- **Provozní kvalifikace.**
  - Nově ověřeno: UNC přes místní SMB, mapovaná jednotka, nedostupné sdílení a jednotka, odepřený zápis (ACL). Místní záloha vždy vznikla a cizí soubory zůstaly.
  - Neověřeno: nativní DPI nad 96 a více monitorů, čisté Windows, NAS a vzdálené SMB, synchronizační klient, skutečně plný svazek.
- **Distribuce.** Uzamčený kandidát Windows x64 framework-dependent je v `artifacts/spb-08/candidate`. Nález L1 (existuje už v `main`): chybí upozornění pro SQLite, SQLitePCLRaw, Microsoft.Data.Sqlite a SharpZipLib.
- **Verze.** Beze změny, návrh je v kap. 8 podkladu.
- **Doporučení.** GO s podmínkami.

### Schválené zadání SPB-09: vypořádání závěrečného review RH-050 (5. 12. 2026)

Nezávislé review proti `main` (`63c2e67..ca21875`) skončilo verdiktem GO s podmínkami bez nálezů P0 a P1. Před uživatelskou akceptací se zbývající nálezy vypořádají v jednom závěrečném bloku na `feature/settings-profiles-backup`. Rozsah oprav je minimální a RH-050 se nerozšiřuje o další funkce.

- **A. P2-1 – evidence automatických záloh.**
  - Chyby deserializace `automatic-state.json` (prázdná, neúplná, nekompatibilní evidence) se převádějí na chybu evidence.
  - Plánovač dokončí úlohu a uvolní svůj stav při všech běžných chybách i zrušení.
  - Poškozená evidence se automaticky nepřepisuje ani nemaže, existující zálohy zůstávají a uživatel dostane konkrétní upozornění.
  - Cílené testy: prázdná evidence, neúplný JSON, neznámé pole nebo nepodporované schéma, neočekávané selhání úlohy, opakovaná kontrola po odstranění příčiny, produkční Shell nad izolovanými daty.
- **B. P2-2 – ACL kořene Recovery.**
  - Uzavřený start zůstává. Bez provozu s vypnutou obnovou a bez automatického přepisování ACL existující evidence.
  - Hlášení odliší nepoužitelná oprávnění složky Recovery od nedokončené obnovy.
  - Doplní se bezpečný postup pro kopírování datové složky a obnovu z externí zálohy. Preferovaným přenosem mezi instalacemi zůstává záloha a obnova RadimHubu.
- **C. P2-3 – velikost ochranných kopií.**
  - Bez automatické retence. Existující stránka Úložiště nebo Diagnostika ukáže jednoduchý přehled velikosti dokončených bodů návratu, migračních kopií katalogu a automatických záloh.
  - Výpočet neblokuje UI, nenarušuje obnovu, nenásleduje přesměrované cesty a nic nemění.
  - Doplní se dokumentace bezpečného ručního úklidu. Nedokončená, nejednoznačná nebo aktivní evidence se nikdy nepovažuje za běžné soubory k odstranění. Správa a retence jsou budoucí rozšíření.
- **D. P2-4 – licenční podklady.** Skutečné licenční texty a upozornění pro Microsoft.Data.Sqlite, SQLitePCLRaw, SQLite / e_sqlite3 a SharpZipLib v distribučním kandidátovi, s ověřením verzí, licencí a přítomnosti v publish výstupu.
- **E. Dokumentace.**
  - Stručný bezpečný postup pro Blocked a Deferred.
  - `ARCHITECTURE.md` podle skutečných projektových referencí.
  - Kvalifikační dokument RH-050 a stav předání.
  - Upozornění k jednosměrné migraci katalogu v14 → v15 a umístění ochranné kopie.
  - Evidence zbývajícího testového dluhu bez přepracování starých průchodů XML a harnessu ImageBatch.
- **F. Doplňující nezávislé review.** Plánování obnovy XML, transakční aplikace katalogu, rollback katalogu a workspace, ochrana při přerušení procesu, pořadí zámků a kontrola revizí. Zaměření na skutečné mezery v nezávislém posouzení, bez rozsáhlého review celého projektu a bez opakování nákladných testů.
- **G. Dokončení.**
  - Cílené testy změněných oblastí a uzamčený Release build. Schválené výsledky SPB-08 se bez konkrétního důvodu neopakují.
  - Přehled vypořádání všech nálezů a finální doporučení pro uživatelskou akceptaci.
  - Commit a push do pracovní větve jsou schválené. `main`, verze komponent, `artifacts/current` a `docs/roadmap-v3` se nemění.
  - Následuje společné review bloku, uživatelská akceptace, schválení verzí, changelogy, finální sestavení a merge.

**Uzavření SPB-09 (5. 12. 2026).** Společné review bloku SPB-09 (`cb5d9d0`, `fa15872`) je schválené. Uživatel přijímá výsledky RH-050, známá omezení i zbývající technický dluh a praktické testování provede samostatně.

### Schválené zadání vydání RH-050 (5. 12. 2026)

Bez další implementační etapy. Známá omezení a testový dluh zůstávají evidované pro budoucí vývoj.

- **Schválené verze.** Shell 0.5.0, Rozcestník 1.14.0, Image Converter 0.5.0, XML Feed Explorer 0.6.0, Kalendář 0.3.0, RadimHub.Core 0.2.0, RadimHub.Controls 0.1.1, RadimHub.XmlFeeds 0.4.0. Storage, Profiles, Backup, Restore a Integration dostanou explicitní 1.0.0. Ostatní komponenty se nemění.
- **Příprava vydání.**
  - Verze a changelogy podle kvalifikačního dokumentu. Jednosměrná migrace katalogu XML v14 → v15 a umístění ochranné kopie musí být výrazně uvedené.
  - Uzavřít SPB-09 a aktualizovat stav RH-050 v aktuální roadmapě.
  - Upřesnit, že měření velikostí ochranných kopií je orientační a že ruční úklid vyžaduje ukončení všech instancí.
  - Ověřit licenční podklady ve výsledném distribučním sestavení.
- **Finální ověření.**
  - Uzamčený Release build a finální kandidát Windows x64.
  - Konzistence verzí, changelogů a distribučních souborů. Produkční start nad izolovanými daty.
  - Závěrečná regrese kvůli změnám produkčního kódu v SPB-09. UI testy postupně, ne souběžně. Neopakovat nezměněné nákladné benchmarky ani už kvalifikovaná speciální prostředí.
- **Příprava merge.** Ověřit aktuální `main`, pracovní větev, čistotu pracovního stromu a připravenost na merge. Commit a push vydání do `feature/settings-profiles-backup` jsou schválené. Merge proběhne až po potvrzení závěrečného reportu.
- **Mimo rozsah.** `docs/roadmap-v3` se nemění. Po RH-050 následuje konsolidace Roadmapy 3.0, potom rebranding RadimNexus a modernizace Shellu.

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

- **RH-050 je dokončená a uzavřená (5. 12. 2026).** Uživatel potvrdil závěrečný report. `main` se fast-forwardem posunul z `63c2e67` na `7662179` a finální kandidát je nasazený v `artifacts/current/`. Podrobnosti jsou v kap. 14.5 [RH-050_QUALIFICATION.md](RH-050_QUALIFICATION.md).
  - **Stav:** žádná rozpracovaná práce, žádná další implementační etapa RH-050.
  - **`docs/roadmap-v3`** se nezměnil.
  - **Na jiném počítači** je potřeba nové sestavení podle kap. 13.5 kvalifikace, protože `artifacts/` se nepřenáší.
  - **Navazující práce:** konsolidace Roadmapy 3.0, potom rebranding RadimNexus a modernizace Shellu. Známá omezení a testový dluh zůstávají evidované pro budoucí vývoj.

- **Vydání RH-050 (ověření před merge, 5. 12. 2026).** Podrobnosti jsou v kap. 14 [RH-050_QUALIFICATION.md](RH-050_QUALIFICATION.md).
  - **Hotovo:**
    - schválené verze a changelogy s výrazným upozorněním na migraci katalogu v14 → v15;
    - roadmapa a přehled verzí;
    - upřesnění orientačního měření a ukončení všech instancí před ručním úklidem;
    - finální kandidát `artifacts/rh-050/candidate` s ověřenými verzemi a licencemi.
  - **Testy (nově):** cílená závěrečná regrese ve schváleném rozsahu (kap. 14.3). Knihovny Backup 13/13, Profiles 13/13, Restore 33/33, ImageProcessing 175/175 a další, ImageBatch 38/39 (známá vada C3), Shell výchozí 62/62, `--ui` 55/55, `--branding` 6/6, `--shell-ui`, `--settings-ui`, `--settings-backup-ui`, `--settings-composition` 21/21 a `--settings-published` 7/7. Zastaralá očekávání verzí v testech jsou opravená.
  - **Převzato ze SPB-08** s doloženou nezměněností kódu: XML sady, průchody XML, UI modulů a zbytek ImageBatch.
  - **Známá selhání a testový dluh:** F2, F3 a F31 jsou zastaralé, ImageBatch C3 je vada harnessu. Přerušovaně selhávají F6 a kliknutí na kartu Rozcestníku v `--ui`.
  - **Před merge beze změny:** `main`, `artifacts/current` a `docs/roadmap-v3`.
  - **Na jiném počítači** je potřeba nové sestavení. Kandidát a logy jsou jen v `artifacts/rh-050/`.
  - **Výsledek:** závěrečný report byl potvrzen a merge proběhl jako fast-forward, viz první bod.

- **SPB-09 je dokončená a připravená ke společnému review a uživatelské akceptaci.** Vypořádání nálezů, doplňující review a důkazy jsou v kap. 13 [RH-050_QUALIFICATION.md](RH-050_QUALIFICATION.md).
  - **Hotovo:**
    - A (P2-1): chyba evidence automatických záloh (`AutomaticBackups.IsUnreadableRecord`), konkrétní upozornění bez přepisu evidence a plánovač, který dokončí každou kontrolu;
    - B (P2-2): `RecoveryRootPermissionsException` a hlášení, které odliší zkopírovanou složku Recovery od nedokončené obnovy;
    - C (P2-3): přehled velikostí na stránce Úložiště, jen čtení metadat bez brány;
    - D (P2-4): licenční podklady SQLite, SQLitePCLRaw, Microsoft.Data.Sqlite a SharpZipLib v `src/RadimHub.XmlFeeds/ThirdPartyNotices`;
    - E: [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md) (Blocked, Deferred, kopie datové složky, nečitelná evidence, ruční úklid, migrace v15), závislosti v [ARCHITECTURE.md](ARCHITECTURE.md) a kvalifikační dokument;
    - F: doplňující review obnovy XML bez nálezu P0–P2, tři pozorování P3 bez opravy.
  - **Testy (nově naměřené):** Release build se zamčenými závislostmi bez chyb, `Backup.Tests` 13/13, `--settings-composition` výběr E3, E5 a SPB-09 13/13, `--settings-published` 7/7 nad kandidátem `artifacts/spb-09/candidate` a vizuální kontrola nových stavů. Úplná regrese a ostatní výsledky SPB-08 jsou převzaté, protože jejich kód se nezměnil.
  - **Beze změny:** verze komponent, `CHANGELOG.md`, `main`, `artifacts/current` a `docs/roadmap-v3`.
  - **Známá nesouvisející selhání:** stejná jako v SPB-08 (F2, F3, F31, ImageBatch C3, přerušovaně F6).
  - **Na jiném počítači** je potřeba nové sestavení. Kandidát a důkazy jsou jen v `artifacts/spb-09/`.
  - **Doporučený další krok:** společné review bloku SPB-09, uživatelská akceptace, schválení verzí a changelogů, finální sestavení a merge.

- **SPB-08 je dokončená a připravená k nezávislému review proti `main`.** Podklad je v [RH-050_QUALIFICATION.md](RH-050_QUALIFICATION.md), shrnutí v části „Kontrola nezbytnosti a výsledky SPB-08“.
  - **Hotovo:**
    - úplná regrese knihoven, Shellu, modulů, UI a XML včetně publikovaného EXE;
    - rozbor F1 a všech selhání s příčinou, dopadem a rozhodnutím;
    - reálné externí cíle (UNC, mapovaná jednotka, nedostupnost, ACL);
    - souhrn bezpečnosti, kandidát Windows x64, návrh verzí a changelogů a doporučení GO s podmínkami.
  - **Testy (nově naměřené):** všechny sady v kap. 3 podkladu. Výchozí `RadimHub.Tests` 62/62, `--ui` 55/55, F1 5/5, průchody XML 24/27, ImageBatch 38/39 (C3 je vada harnessu). Převzaté jsou výsledky D4.7, D5.3, E5 a E6 s uvedeným důvodem.
  - **Změny:** pouze testy, testovací hook (povinný izolovaný kořen) a dokumentace. Produkční kód, verze, `main`, `artifacts/current` ani `docs/roadmap-v3` se nemění.
  - **Známá nesouvisející selhání:**
    - průchody F2, F3 a F31 jsou zastaralé od změn UI v `main`;
    - ImageBatch C3 (DragDrop na vlákně MTA v harnessu);
    - F6 přerušovaně na časování textu rozsahu.
  - **Neověřeno:** nativní DPI nad 96 a přesun mezi monitory, čisté Windows, NAS a vzdálené SMB, synchronizační klient, skutečně plný svazek. Nekooperující zápis zůstává zdokumentovaným omezením.
  - **Na jiném počítači** je potřeba nové sestavení. Kandidát, Release build, logy a důkazy jsou jen v `artifacts/spb-08/`.
  - **Doporučený další krok:** nezávislé review proti `main`, vypořádání nálezů, uživatelská akceptace, schválení verzí (L1 před distribucí) a merge.

- **Dokončeno:** SPB-01 až SPB-07B prošly příslušným review, SPB-07B uživatel uzavřel 2. 12. 2026. SPB-07C C1 (datová vrstva, typovaný profil a migrace Image Converteru) je implementovaný a ověřený. C2 (reentrantní brána, dokončení přerušené inicializace, ochrana cest a profily v modulu) prošel review 3. 12. 2026. C3.1 (opravy po review C2) je implementovaný a ověřený. C3.2 (záloha a obnova Image Converteru, zmrazení modulu, ochrana před zastaralým zápisem) a C3.3 (sdílené služby, registrace v `HubComponents`, centrální správa profilů v produkci) jsou implementované a ověřené. Tím jsou splněné všechny body zadání C3.
- **Předchozí uzavřené bloky:** uživatel schválil integraci `ce45086` a uzavřel SPB-07C. D1, D2 a D2.1 schválil a uzavřel na `2e2c13b`. D3.1 je hotový. Uživatel uzavřel D3.2 a D3.2.1 na `dd52533`, D3.3 na `7921432`, D3.4 na `56e1879` a D3.5 na `3b23721`. D3.6 i celou plánovací vrstvu D3 uzavřel 4. 12. 2026 na `43998a0` a D4.1 téhož dne na `11a0841` s potvrzením rozhodnutí 1–6. D4.2 téhož dne uzavřel na `a4572bd`, logy `artifacts/d42-*.log` zůstávají pro závěrečnou kvalifikaci. D4.3 uzavřel na `731a514` s rozhodnutími v části „Schválená rozhodnutí po D4.3“. Uživatel schválil rozdělení D4.4.1–D4.4.4 (`3b299f9`), rozhodnutí 1–5 a zadání D4.4.1.
- **D4.4.1 schválený a uzavřený uživatelem na `b20276d`.** Platí schválená invalidace validátoru při ruční změně zdroje a zachování historické akvizice. Ověření je v části „Dokončení SPB-07D.4.4.1“.
- **D4.4.2 je schválený a uzavřený uživatelem na `9fed597`.** Výsledky a omezení jsou v části „Ověření a omezení D4.4.2“.
- **D4.4 je uzavřená.** Uživatel schválil D4.4.3 na `c35f602` a D4.4.4 na `6cd864f`. Ověření existujícího i prvního zápisu katalogu je v částech „Ověření a omezení D4.4.3“ a „Ověření a omezení D4.4.4“.
- **D4.5 je schválená a uzavřená na `ea37aa7`.** Uživatel přijal výsledky cílených regresí. Doklady obou pádů procesu a evidence po selhání druhého cíle jsou v ověření D4.5.
- **D4.6.1 je schválená a uzavřená na `1154b5f`.** Ověření ochranných kopií, zámků a stavu `Deferred` je v části „Ověření D4.6.1“. Logy a snímky jsou v `artifacts/spb-07d461/`.
- **D4.6.2 je schválená a uzavřená na `f178710`.** Koordinátor ověřuje přesné hodnoty i při přeskočení již obnoveného katalogu. Zkouška triggeru potvrdila odmítnutí vedlejšího zápisu a zachování žurnálu i kopií. Uzamčený Release build, dva nové scénáře a osm přímých regresí prošly.
- **D4.6.3 je schválená a uzavřená na `7312da2`.** Uživatel potvrdil vypořádání připomínky P2.
- **D4 je schválená a uzavřená s rozhodnutím GO na `1197c88`.** Rozhodnutí z review jsou v části „Uzavření D4 po review“. Podrobnosti D4.7 jsou v částech „Schválené zadání SPB-07D.4.7“ až „Ověření D4.7“.
  - **Hotovo:**
    - kvalifikace na syntetickém katalogu 2,4 GB;
    - oprava N1 (rozsah kontrol snímku a překlad poškozené stránky na `XmlBackupCatalogIntegrity`) s testem na skutečně poškozených stránkách;
    - ověření se skutečným starším vydáním `origin/main` a skutečným symbolickým odkazem;
    - souhrn akceptačních kritérií D4.1–D4.7 a doporučení GO s podmínkami.
  - **Testy:** uzamčený Release build celého řešení 0/0. Kvalifikace 6/6, `d42` 13/13 se starším vydáním, `d441` 6/6 a sedm XML sad obnovy a exportu bez selhání. `--settings-xml-live-validation` měla jedno přerušované, prokazatelně nesouvisející selhání a pak prošla 7/7 dvakrát.
  - **Rozhodnutí pro review:**
    - N2: délka migrace na HDD a zúžení závěrečné kontroly před aktivací v D5;
    - zda spustit úplnou regresi RadimHubu už před D5, nebo až před sloučením;
    - přijetí omezení po D4.7.
  - **Neověřeno:** SSD a síťové úložiště, skutečně plný svazek, mapovaná síťová jednotka, NAS/SMB a nekooperující zápis do workspace (SPB-08).
  - **Přenos:** logy, Release sestavení a starší vydání (`legacy-bin`) jsou v `artifacts/spb-07d47/`, včetně diagnostických skriptů měření v Pythonu. Fixture o velikosti 6,8 GB lze vygenerovat znovu, proto se po měření smazala. Opakování vyžaduje nové vytvoření fixture, které trvá asi 20 minut, a na jiném počítači nové sestavení. Starší vydání se vytvoří z `git archive 63c2e67`.
  - **Verze:** D4.7 nevydává žádnou komponentu. Oprava snímku je součástí nevydané obnovy XML v15 a produkční aktivace čeká na D5. Verze XML modulu a knihovny se posoudí s integrací RH-050.
  - **Doporučený další krok:** společné review D4, potom zadání D5.
- **SPB-07E je připravena ke společnému souhrnnému review.** Zadání, kontrola nezbytnosti a návrh rozdělení E1–E7 jsou v části „Uzavření SPB-07D a schválené zadání SPB-07E“.
  - **Hotovo:**
    - E1: záznam review D5, zadání, kontrola nezbytnosti a rozdělení. Uživatel přijal všechna tři doporučená rozhodnutí;
    - E2: sdílené pronájmy brány, výhradní vstup koordinátoru s omezeným čekáním a zápisy katalogu a workspace XML pod bránou. Ověření je v části „Ověření E2“;
    - E3: produkční kompozice Shellu, startovní zotavení před editory, jedna brána pro všechny zapisovatele a aktivace migrace XML. Ověření je v části „Ověření E3“;
    - E4: produkční obnova přes `RecoveryLifecycle`, zmrazení modulů a ochrana konceptů, výsledky `RolledBack`, `Blocked`, `Deferred` a `Committed` a řízený restart. Ověření je v části „Ověření E4“.
    - N1 z doplňujícího review E2–E4: čekající změna workspace XML ani změna Image Converteru po náhledu se obnovou neztratí. Ověření je v části „Doplňující review E2–E4 a oprava N1“.
    - E5: místní schválení volného textu XML v ruční záloze, uložení plánu, plánovač na pozadí a oznámení chybějícího schválení. Ověření je v části „Ověření E5“.
    - Review E5: uživatelka uzavřela připomínku k souběhu na `359c645`. Výsledky jsou v části „Vypořádání souběhu E5“.
    - E6: schválená na `981b241`. Matice, snímky a kandidát jsou v části „Ověření a podklady pro review E6“.
    - E7: N2, N3, hlášení pro XML v14, produkční start a skutečné restarty jsou ověřeny na izolovaných syntetických datech. Přehled kritérií, testy, snímky a uzamčený kandidát jsou v částech „Akceptační přehled SPB-07E“ a „Výsledky a doporučení E7“.
  - **Zbývá:**
    - společné souhrnné review E7 a celé SPB-07E. Po schválení následuje SPB-08 a poté nezávislé review, uživatelská akceptace a schválení merge.
  - **Známá nesouvisející selhání:**
    - `--xml-feed-explorer-f1` 1/5, stejné i na `1ff941b` (viz oprava N1).
  - **Neověřeno:** nativní DPI nad 96, přechod mezi monitory, skutečná síťová a synchronizovaná úložiště a ostatní prostředí určená pro SPB-08.
  - **Na jiném počítači** je potřeba nové sestavení.
- **D5 je schválená a uzavřená na `aad8f69`, s ní celá SPB-07D.** Zadání, kontrola nezbytnosti a rozdělení D5.1–D5.5 jsou v části „Schválené zadání SPB-07D.5“.
  - **Hotovo:**
    - D5.1: záznam review D4, zadání a kontrola nezbytnosti. Cílené ověření knihovny obnovy po review: `RadimHub.Restore.Tests` 31/31;
    - D5.2: zmrazení, vypuštění, vyřazení a nové otevření modulu, čekání `RecoveryLifecycle` na vypuštění a oprava čtení snímku s otevřeným modulem. Ověření v části „Ověření D5.2“. Povinná vizuální kontrola uzavřeného stavu proběhla v D5.3;
    - D5.3: skutečné fáze otevírání a převodu, zrušení s přerušením čtecích kontrol, volitelná migrace pod bránou, zúžení závěrečné kontroly (N2) a oprava čitelnosti uzavřeného stavu. Ověření v části „Ověření D5.3“;
    - D5.4: registrace XML v `HubComponents` a sekce náhledu kandidáta v kontraktu plánu, v XML i v Nastavení. Ověření v části „Ověření D5.4“;
    - D5.5: příčina selhání `UnavailablePath` (pracovní adresář s malým písmenem jednotky, chyba testu bez bezpečnostního dopadu) a oprava testu, uzamčený Release build celého řešení 0/0, záznamy pro SPB-08 a prohlášení k verzím. Podrobnosti jsou v části „D5.5: rozbor přerušovaného selhání, build a předání“.
  - **Testy D5 (nově naměřené):**
    - `RadimHub.XmlFeeds.Tests d42` 16/16;
    - `--settings-xml-lifecycle` 12/12;
    - `RadimHub.Restore.Tests` 32/32;
    - `--settings-ui` 5/5 se snímky;
    - `--settings-xml-live-validation` 7/7 s oběma zápisy jednotky;
    - regrese `--settings-xml-restore` 62/62, `--settings-rozcestnik` 14/14, `--settings-imageconverter` 34/34, `--settings-shell` 6/6, `--settings-integration` 12/12, `--settings-xml-export` 12/12, `catalog-apply` 9/9, `catalog-rollback` 8/8, `d441` 6/6 a `e1` 3/3.

    Úplná regresní sada neproběhla, patří do SPB-08 před sloučením.
  - **Zbývá v D5:** nic. Následuje společné review D5, SPB-07E začne až po něm.
  - **Rozhodnutí k review z D5.4:** export a plánované zálohy s XML ve výchozím výběru selžou uzavřeně, dokud místní schválení volného textu (SPB-07E) neexistuje.
  - **Dřívější nález z D5.4:** spodek stránky Obnova nešel při logickém 125–200 % v malém okně odrolovat. Opravu a rozsah jejího ověření popisuje E6.
  - **Omezení D5.3 pro SPB-07E a SPB-08:**
    - migrace drží globální bránu zapisovatelů po celou dobu převodu, na 2,4 GB až minuty. Ostatní zapisovatelé, kteří nečekají, mezitím selžou. Omezené čekání patří do SPB-07E;
    - zápis kopie nejde přerušit;
    - skutečný přechod DPI monitoru se neověřoval;
    - produkční Shell migraci zatím nespouští.
  - **Na jiném počítači** je potřeba nové sestavení, `artifacts/` se nepřenáší. Release sestavení, logy a snímky D5 jsou v `artifacts/spb-07d5/`. Mezivýstupy `obj` a prázdné pracovní složky jsem smazal.
  - **Známé nesouvisející selhání:** 3 kroky zastaralé sady `--xml-feed-explorer-f1`, shodně na `1197c88`.
  - **Verze:** D5 nevydává žádnou komponentu (zdůvodnění v části D5.5).
  - **Doporučený další krok:** společné review D5, zejména:
    - rozhodnutí o exportu bez místního schválení volného textu;
    - dřívější nález s rolováním stránky Obnova při vysokém měřítku;
    - omezení pro SPB-07E a SPB-08.
- **Ověření D4.3.** Release build celého řešení `RadimHub.slnx` v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - `RadimHub.Tests --settings-xml-restore` prošel 62/62. Z toho je devět nových testů D4.3 nad skutečným katalogem v15, kterému `Local` doplní historii, síťovou důvěru zdroje a místní potvrzení revize, a nad skutečným workspace:
    - **živý WAL:** čtenář drží snímek, takže zápis aplikace zůstane jen ve WAL. Soubor DB bez WAL změnu neobsahuje. Kopie ji obsahuje a schéma i řádky všech tabulek včetně historie, důvěry a potvrzení se shodují s živým katalogem. Kopie má značku `(2, null)`, režim `delete` a žádný postranní soubor, ověří se i samotná v jiné složce a živé soubory se nezmění;
    - **poškozená, zaměněná a změněná kopie:** zkrácená kopie, přepsané stránky, cizí soubor, cizí `application_id`, postranní `-wal`, `-journal` a `-shm`, migrační kopie v14, kopie pozdějšího stavu i kopie změněná platným zápisem po ověření se odmítnou. Druhá kopie do cesty existující kopie selže a ověřenou kopii nezmění;
    - **inventář migračních kopií:** stavy `Ready`, `Incomplete`, `Damaged` a `Unclassified`, jejich pravidla úklidu, `VerifyManifest`, obsah manifestu a pravidla úklidu artefaktů obnovy. Inventář nic nemaže;
    - **změna originálu během kopie:** zápis do živého katalogu během kopie zastaví přípravu (`XmlRecoveryCopyRevision`) bez stagingu a `pending`. Zápis do studeného katalogu je vyloučen a kopie buď odpovídá originálu, nebo se odmítne. Kopie workspace drží bajty přečtené před změnou;
    - **kapacita po svazcích:** podvržené svazky koordinátoru s nedostatkem jen na úložišti obnovy, jen na datovém svazku a na společném svazku, kde se požadavky sčítají. Hranice `Required − 1` a přesná hodnota, kapacita uvnitř kopie a skutečné svazky;
    - **selhání zápisu a flush:** selhání ve fázích `Claimed`, `Copied` a `Written` přes koordinátor i přímo kopii smaže a nezanechá staging. Nedostupná složka nic nevytvoří;
    - **workspace:** existující se zkopíruje přesně po bajtech a změněný bajt se odmítne. U chybějícího se nic nevytvoří a kopie se odmítne. Chybějící úložiště modulu koordinátor nekopíruje a modul nevytvoří;
    - **podmínky preflightu:** odmítne v14 (`XmlRestoreCatalogMarkerRequired`), kandidáta jiného cíle i cizí dokument a vyčerpanou značku. Odmítnutý zápis při vyčerpané značce se celý vrátí;
    - **zabití skutečného procesu během přípravy kopie** ve fázi `Claimed` (prázdná, neověřitelná kopie) a `Copied` (zapsaná, ale nikde nezaevidovaná kopie): staging zůstane jako `Staging` s pravidlem `Review` a bez žurnálu, data se nezmění, zotavení skončí `Clean` a nová příprava staging nechá být.

    Ve všech případech selhání se kontroluje, že nezůstal staging, `pending` ani `active` a že se aktivní data bajtově ani revizí nezměnila. Zbylých 53 testů D3 a D4.2 je regrese plánovací vrstvy, revizí a kontraktu značky.
  - `RadimHub.Restore.Tests` prošla celá 28/28, protože se změnil sdílený koordinátor. Nový scénář `RecoveryCopies` pokrývá:
    - součet po svazcích a oddělené svazky;
    - přetečení součtu i požadavku kopie a záporný odhad;
    - skutečné svazky;
    - smazání vlastního stagingu po selhání kopie a ověření;
    - změnu originálu po ověřené kopii (`RestorePlanChangedException`);
    - změnu kopie po ověření: `Blocked`, `pending` s druhem `Blocked`, `active` s druhem `ActiveEvidence`, úklid `Never`, zablokovaní zapisovatelé, nezměněná data.
  - Regrese:
    - `RadimHub.Tests --settings-xml-export` 12/12 (změněné čtení rozpočtu konfigurace);
    - `--settings-integration` 11/11 (inventář artefaktů);
    - `RadimHub.XmlFeeds.Tests d42` 13/13 (migrace přes nový `CatalogCopy`, audit) a `c1` 5/5.
  - Osm mechanismů bylo dočasně vypnuto a testy je zachytily:
    - maximum místo součtu na svazku;
    - nesmazaný staging;
    - ignorované požadavky datového svazku;
    - nekontrolované sčítání;
    - vynechané porovnání stampu kopie;
    - vynechaná kontrola vyčerpané značky;
    - kopie ponechaná v režimu WAL;
    - vynechaná kontrola postranních souborů.

    Soubory se poté obnovily ze zálohy.
  - Neprovedené testy:
    - `d1`, `updates`, `index` a `check`. Změna značky se týká jen commitu v15, který pokrývají `d42` a `MarkerContract`, a změna kopie jen migrace, kterou pokrývá `d42`;
    - Kalendář, profily, zálohy a přenosy dokumentových modulů. `DocumentRestoreTarget` jen vytáhl stejný zápis (`CreateNew`, `WriteThrough`, `Flush(true)`) do `RecoveryCopyFile` a sestavení všech konzumentů prošlo;
    - kompletní regresní sada, benchmarky a vizuální kontrola, protože jde o dílčí blok bez UI.
- **Známá omezení D4.3.**
  - Pro XML koordinátor skončí na `ExpectedRevision` prvního kroku (katalog). Kopie workspace se proto v běhu koordinátoru zatím nevytváří a testuje se přímo na cíli. Kontrolu originálu po kopii (`CheckOriginals`) dokládá syntetický cíl v `RadimHub.Restore.Tests`.
  - Kopie zabitá po `BackupDatabase` může být úplný a ověřitelný soubor. Nikde ale není zaevidovaná, zotavení ji nečte a staging je určený k review.
  - Odhad růstu WAL a dočasných souborů je konzervativní vzorec bez měření. Kvalifikace na velkém katalogu patří do D4.7.
  - Volné místo je okamžitý údaj. Kopie ho ověří znovu před zápisem a aplikace v D4.4 musí zvládnout `SQLITE_FULL` rollbackem.
  - Zapisovatelé katalogu zatím nejsou produkčně za branou (D5 a SPB-07E). Souběžný zápis během kopie proto zachytí ověření revize, u studeného katalogu sdílený handle.
  - Úklid ani retence nejsou implementované. Limity jsou jen návrh k review. Složka migračních kopií se určí při aktivaci migrace a `CatalogCopy` u ní ověřuje odkazy a místní pevný svazek, ne ACL.
  - Staging vedle existujícího `pending` se konzervativně klasifikuje jako `Unclassified`.
  - Pro kvalifikaci se eviduje dostupnost .NET pro testovací worker. Kroky s podvrženým workerem (`check`: „Worker memory ceiling…“, `index`: `Protocol`) končí `EndOfStreamException`, protože `WorkerClient` spouští worker s vyčištěným prostředím a .NET je na tomto počítači jen uživatelsky (`%LOCALAPPDATA%\Microsoft\dotnet`) bez registrace. Produkční izolace workeru se nemění.
  - Git nepřenáší `artifacts/`. Na jiném počítači je pro testy potřeba nové sestavení Release.
- **Ověření D4.2.** Release build celého řešení `RadimHub.slnx` v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - Nová kontrola `RadimHub.XmlFeeds.Tests d42` prošla 13/13 kroků:
    - nový katalog bez volby zůstává v14, s volbou vzniká v15 pod bránou;
    - migrace katalogu v14 se skutečnými daty (skupina, dva feedy, akvizice, aktivní strukturální index): pořadí brána → kopie → migrace → COMMIT → uvolnění brány, zápis jiného spojení během kopie zablokovaný, beze změny obsahového otisku i exportu s historií; ochranná kopie ve stavu v14 v režimu `delete` se stejným počtem stránek, `integrity_check` a otiskem; opakované otevření nic nemigruje;
    - značka: zápis stejného obsahu ji zvýší, čtení a zápis bez zasaženého řádku ne, identifikovaná operace se zapíše a další běžný zápis ji vynuluje;
    - rollback zachová značku i data; chybějící řádek značky vrátí i data;
    - dávky indexu zvyšují značku právě jednou za dávku. Rozdíl dvou sestavení s `BatchRecords` 1 a 2048 se shoduje s rozdílem počtu dávek;
    - otevření, obnova (`Renew`, `TryRenew`) a uvolnění lease pinů značku nemění;
    - odmítnutí kapacity přesně na hranici `Required − 1`, migrace s `Required` projde;
    - odmítnutí neplatné kopie (změněný obsah, `user_version`, poškozená stránka) s nedotčenou v14 a smazanou kopií;
    - odmítnutí katalogu mimo WAL a porušení FK bez zápisu;
    - přerušení výjimkou po kopii a po migraci; skutečné zabití procesu před COMMIT (v14, ověřená osiřelá kopie) a po COMMIT (úplná v15);
    - odmítnutí v15 bez značky, s poškozenou značkou a v16 konstruktorem, migrací, `Verify` i čtením exportu, se shodnými bajty DB a bez WAL;
    - skutečné starší sestavení z `artifacts/current` (`RadimHub.XmlFeeds` 0.3.0.0, načtené v odděleném `AssemblyLoadContext`) otevře v14 a v15 odmítne `UnknownCatalog` bez zápisu;
    - ověřovací otevření nezapisuje, proběhne vedle otevřené zápisové transakce jiného spojení a starší schéma odmítne;
    - statický audit 69 zdrojových souborů a 8 zápisů pinů.
  - Dvě mutace testy zachytily: počítání změn pinů do značky a vynechání porovnání obsahu kopie. Soubory se poté bajtově obnovily, což ověřily kontrolní součty.
  - `RadimHub.Tests --settings-xml-restore` prošel 53/53. Z toho jsou dva nové testy D4.2: revize v15 (`xml-catalog-v15:1:-:` se stejným obsahovým otiskem jako v14), shodný export, payload i plán nad v15, zneplatnění potvrzení koordinátorem po zápisu stejného obsahu a kontrakt `ExpectedCatalog`. Zbylých 51 testů D3 je regrese plánovací vrstvy a revizí.
  - `RadimHub.Tests --settings-xml-export` prošel 12/12 jako regrese změněného čtení katalogu.
  - Regrese katalogu v `RadimHub.XmlFeeds.Tests`, které procházejí změněným otevřením, commitem, dávkami indexu a piny:
    - `c1` 5/5 (včetně rollbacku DDL migrace a neznámé verze);
    - `d1` 2/2;
    - `updates` 4/4 (plánovač včetně ověření `verifyAgain`);
    - `index` 6/6 věcných kroků (aktivace, piny starého čtenáře, migrace 4 → 5, pád po commitnuté dávce, skutečné `SQLITE_FULL`, zrušení během zápisu, preflight);
    - `check` 7/7 kroků až po krok limitů workeru (včetně odmítnutí neznámého schématu).
    - `c1`, `check` a `d42` se po poslední opravě chybové cesty inicializace spustily znovu. `d1` a `updates` proběhly těsně před ní; oprava mění jen větev výjimky během zapisující inicializace, kterou tyto sady nevyvolávají.
  - **Známé nesouvisející selhání.** Kroky s podvrženým workerem (`check`: „Worker memory ceiling, watchdog…“, `index`: `Protocol`) končí `EndOfStreamException`. Testovací exe spuštěné jako worker hlásí „the default install location cannot be obtained“. `WorkerClient` worker spouští s vyčištěným prostředím a .NET je na tomto počítači nainstalovaný jen uživatelsky (`%LOCALAPPDATA%\Microsoft\dotnet`) bez registrace v registru, takže framework-dependent proces runtime nenajde. Stejně selhává z Git Bash i PowerShellu. `WorkerClient`, `IndexWorker` ani fixture se v D4.2 nezměnily. Index se proto spustil ještě jednou s dočasně vynechaným krokem `Protocol` a soubor se pak bajtově obnovil.
  - Neprovedené testy:
    - `RadimHub.Restore.Tests`, Kalendář, profily a zálohy, protože se `src/RadimHub.Restore` ani úložiště dokumentů nemění;
    - ostatní sady `RadimHub.XmlFeeds.Tests` (mapování, historie, hledání, benchmarky) — jdou přes stejný `Use` a commit, které pokrývají spuštěné sady; benchmarky změna neovlivní nad rámec dvou čtení pragma na transakci;
    - kompletní regresní sada, protože jde o dílčí blok bez vydání;
    - vizuální kontrola, protože se UI nemění.
- **Známá omezení D4.2.**
  - Migrace se v produkci nespouští. Modul nepředává `CatalogUpgrade`, takže katalogy uživatelů zůstávají v14, dokud aktivaci neschválí další blok. Starší schémata se dál migrují na v14 beze změny a bez ochranné kopie.
  - Kopie po zabitém procesu zůstává v adresáři kopií jako ověřený artefakt. Úklid a retenci řeší D4.3.
  - Migrace kopíruje celou DB a kopii ověřuje úplným `integrity_check` a obsahovou projekcí. Čas a místo na velkém provozním katalogu nejsou změřené (D4.7). Projekce používá rozpočet exportu (100 000 řádků konfigurace, 64 MiB), takže katalog nad ním migraci odmítne (`XmlBackupCatalogBudget`).
  - Značku hlídá společný commit a statický audit, ne triggery (rozhodnutí 3). Audit omezuje místa, kde vznikají spojení a transakce. Nový zápis mimo tato místa nebo zápis v autocommitu přes povolenou relaci by audit neodhalil sám; zachytí ho jen revize povoleného výčtu.
  - Test skutečného staršího sestavení čte `artifacts/current/RadimHub.XmlFeeds.dll`. Na počítači bez tohoto sestavení se krok vypíše jako `SKIP`.
  - Git nepřenáší `artifacts/`. Na jiném počítači je pro testy potřeba nové sestavení Release.
- **Ověření D4.1.** Release build celého řešení `RadimHub.slnx` v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - `RadimHub.Restore.Tests` prošla 27/27, včetně nového scénáře `TerminationReleasesViews`.
  - Data a úložiště Kalendáře prošly 44/44, z toho tři nové testy `DocumentFile`. Spuštěné byly opakovaně jako zátěž, vždy 44/44.
  - Jako přímí konzumenti změněné publikace `DocumentFile` a koordinátoru prošly `RadimHub.Profiles.Tests` 13/13, `RadimHub.Backup.Tests` 12/12, `--settings-shell` 6/6 a `--settings-integration` 11/11.
  - Zátěžové dávky a mutační kontroly jsou popsané v „Implementace SPB-07D.4.1“.
  - Neprovedené testy:
    - XML sady exportu a obnovy, protože se XML kód ani kontrakt obnovy nemění;
    - Image Converter, Rozcestník a UI. Změna sdílené publikace se týká jen selhání přejmenování a sestavení ji pokrývá;
    - benchmarky;
    - vizuální kontrola, protože se UI nemění.
- **Známá omezení D4.1.**
  - Dva časné výskyty `Blocked` ve `FileCrash` a `InterruptedRollback` zůstávají neobjasněné. Od doplnění výpisu příčiny se nezopakovaly.
  - Přiřazení přechodného držitele souboru konkrétnímu procesu (pravděpodobně ESET) není prokázané.
  - Workspace a ostatní vlastní `File.Move` mimo `DocumentFile` opakování nemají.
  - Inventář a kontrakt jsou návrh k review a kód katalogu ani modulu zatím nemění.
- **Ověření D3.6.** Release build celého řešení `RadimHub.slnx` v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - `RadimHub.Tests --settings-xml-restore` prošel 51/51. Z toho je osm nových testů D3.6. Zbylých 43 testů D3.2–D3.5 slouží jako regrese změn sdílené analýzy, cest a stavby katalogu.
  - Nové testy vedou celý průchod od přenosné zálohovací obálky (`BackupEngine` a `XmlFeedExplorerBackup.Create`) přes `RestorePlanner` až po potvrzený komponentový plán. Používají skutečný katalog v14 vytvořený doménovým API a workspace 1 a 2 v izolovaných kořenech. Pokrývají:
    - sloučení i nahrazení do chybějících úložišť bez jejich vytvoření a do existujících úložišť;
    - opakovaný import nad naplánovaným výsledkem bez změny a determinismus kandidátů, mapy i otisku, i při jiném pořadí rozhodnutí;
    - kopii celého referenčního grafu (zdroje, profil, revize, politika, předvolby workspace a pracovní feed) a vazbu rozhodnutí na otisk;
    - pravidla cest, přednost individuální cesty, všechny chráněné kořeny, nadřazenou složku s maskou, smyčkové UNC, kolizi ve výsledném katalogu a zachování oprávnění mimo kandidáta;
    - blokované odstranění s historií a ochranu aktivní generace při převzetí přeřazeného feedu;
    - zneplatnění potvrzení koordinátorem po změně workspace, přejmenování feedu, změně síťové důvěry zdroje (přenosný payload zůstal stejný), místním potvrzení revize, nové historii a smazání či vytvoření workspace;
    - vazbu každé bezpečnostní podmínky na kandidáta a finální invarianty, limity a pořadí konfliktů.
  - Osm mechanismů bylo dočasně vypnuto a testy je zachytily: revize bez historie, kontrola cest výsledku, kontrola nadřazené složky, smyčkové UNC, změny cest v kandidátovi, pravidlo pozastavení feedu, limit schématu a revize workspace zaměněná za revizi katalogu. Soubory se poté bajtově obnovily, což ověřily kontrolní součty.
  - `RadimHub.Tests --settings-xml-export` prošel 12/12 jako regrese změněného čtení workspace a parsování payloadu.
  - Sdílená sada `RadimHub.Restore.Tests` prošla 25/26, včetně čtyř scénářů komponentového plánování z D3.1. Scénář `Process termination before and after SQLite COMMIT` (`SqliteCrash`) skončil `SQLite Error 10: disk I/O error` při čtení syntetického SQLite cíle a při samostatném opakování prošel 1/1. D3.6 nemění `src/RadimHub.Restore` ani `tests/RadimHub.Restore.Tests`, scénář tedy prochází výhradně nezměněným kódem. Eviduje se jako známé přerušované nesouvisející selhání a dál se nezkoumal. Příčinu objasnila D4.1: test četl dřív, než Windows uvolnil mapovaný pohled zabitého procesu.
  - Neprovedené testy:
    - sady Rozcestníku a Shellu. Přibyly jen dvě čtecí metody bez změny existujících cest a sestavení je pokrývá;
    - sady UI, benchmarky a vizuální kontrola, protože se UI nemění;
    - výkon na velkém provozním katalogu. Náhled čte katalog pětkrát (revize obou cílů před výpočtem a po něm a jednou plán) a agregace historie podle revize čtou `ObservationRevisions` a `StructureComparisons` celé.
- **Známá omezení D3.6.**
  - Revize katalogu je obsahová projekce bez transakční značky. Zápis, který nezmění čtený obsah ani historii, ji nezmění. Značku doplní D4.
  - Kontrola cest je lexikální. Junction, mapovaná jednotka, plně kvalifikovaný název počítače nebo jiné sdílení vedoucí do chráněného úložiště se lexikálně nepoznají. Skutečnou identitu cíle ověří místní schválení a použití zdroje v D4 a D5.
  - Workspace se při konfliktu katalogu nepromítá. Jeho konflikty a resety se ukážou až po vyřešení konfliktů katalogu.
  - Limit 512 KiB se posuzuje na přenosné podobě workspace.
  - Komponentový plánovač ani cíle nejsou produkčně registrované. Zapisující kroky cílů odmítají až do D4.
- **Ověření D3.5.** Release build celého řešení v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - `RadimHub.Tests --settings-xml-restore` prošel 43/43. Z toho je deset nových testů D3.5. Zbylých 33 testů D3.2–D3.4 slouží jako regrese změn sdíleného grafu a analýzy.
  - Nové testy pokrývají:
    - workspace ve sloučení i nahrazení včetně voleb `KeepLocal` a `UseIncoming`;
    - chybějící, `null` a přítomnou prázdnou konfiguraci a formát schématu;
    - přemapování feedů, skupin, sémantických polí a lokálních vazeb ve všech předvolbách a druzích profilů;
    - kolize ID a názvů profilů a zákaz kopie nastavení;
    - opakovaný import přemapovaných, kopírovaných a přejmenovaných předvoleb v obou režimech;
    - zachování místních referencí;
    - povinné reference, retarget a každý potvrzovaný reset;
    - ruční rozsah hledání;
    - přemapování povolených cest a odmítnutí zakázaných;
    - doménovou validaci proti výslednému katalogu, limity knihoven, schválení veřejného HTTP a determinismus.
  - Sedm mechanismů bylo dočasně vypnuto a testy je zachytily. Šlo o přemapování místních položek příchozí mapou (2 selhání), dřívější přejmenování (1), přechod vyprázdněného rozsahu na `All` (1), kontrolu chráněného kořene (1), přenos schválení HTTP (1), surové reference v obsahu (1) a tiché resety (4). Soubory se poté bajtově obnovily.
  - Neprovedené testy:
    - `--settings-xml-export`, protože export, validace ani kontrakt zálohy se nezměnily a graf používá jen obnova;
    - sady UI, obnovy a benchmarky, protože jde o plánovací kód bez produkčního použití;
    - vizuální kontrola, protože se UI nemění.
- **Známá omezení D3.5.**
  - Překročení limitu knihovny ani povinná reference ponechané místní předvolby na položku odstraněnou nahrazením nemají vlastní volbu. Řeší je rozhodnutí o katalogu (`KeepLocal`) nebo sloučení. Odstranění místní předvolby rozhodnutím zatím není k dispozici.
  - Klíče rozložení panelů a tabulek nejsou reference a přenášejí se beze změny.
  - `XmlRestorePaths` zatím nemá produkčního volajícího. Chráněné kořeny dodá D3.6.
- **Ověření D3.4.** Release build celého řešení v uzamčeném režimu prošel bez chyb a varování. Výsledky jsou nově naměřené.
  - `RadimHub.Tests --settings-xml-restore` prošel 33/33. Z toho je osm nových testů D3.4. Zbylých 25 testů D3.2–D3.3 slouží jako regrese přesunu stavby kandidáta a úpravy analýzy.
  - Nové testy pokrývají:
    - nahrazení existujícího katalogu a ponechané místní objekty;
    - `absent` proti přítomné prázdné části;
    - rozsah odstranění a blokaci každého druhu historie;
    - historický význam polí a revizí;
    - přemapování, idempotenci a determinismus;
    - invalidaci generací pro sloučení i nahrazení;
    - podmínky místní aktivace;
    - čtení historie ze skutečného read-only snímku v14 s generacemi, sdílenými těly, akvizicí, pozorováním, pokusem, validátorem a potvrzením. Test ověřuje, že se soubory modulu nezměnily.
  - `RadimHub.Tests --settings-xml-export` prošel 12/12 jako regrese změněného čtení katalogu.
  - Tři mechanismy byly dočasně vypnuté a testy je zachytily. Při vypnutí dřívější kopie v analýze selhal jeden test. Když historie neblokovala, selhalo pět testů. Když se ignorovala změna zdroje, selhaly tři. Soubory se poté bajtově obnovily.
  - Neprovedené testy:
    - sady UI, obnovy a benchmarky. Změny se týkají jen plánovacího kódu bez produkčního použití a read-only čtení, které pokrývá export;
    - výkon čtení historie na velkém provozním katalogu. `ObservationRevisions` a `StructureComparisons` nemají index začínající revizí, takže agregace je čtou celé.
- **Známá omezení D3.4.**
  - Odstranění položky s historií nemá v nahrazení žádnou volbu. Jediná cesta je sloučení. Archivace nebo úmyslné odstranění historie je samostatné produktové rozhodnutí.
  - Ochrana se plánuje jen pro aktuální generace. Generace ve stavu `Retired` podléhají běžné retenci, kterou obnova do místní aktivace politiky nespustí.
  - `CaptureForRestore` zatím nemá produkční volající.
- **Ověření D3.3.** Release build celého řešení v uzamčeném režimu prošel bez chyb a varování. `RadimHub.Tests --settings-xml-restore` prošel 25/25: devět nových testů D3.3 a 16 testů D3.2 a D3.2.1 jako regrese změn sdílené analýzy. Nové testy pokrývají:
  - sloučení do chybějícího a existujícího katalogu, z chybějící a prázdné části a odmítnutí nevhodného vstupu;
  - shodné a nové položky;
  - volby `KeepLocal`, `UseIncoming` a `CopyIncoming`;
  - kopii celého závislého grafu feedu a opakovaný import;
  - pořadí zdrojů, fallback, prioritu a limit zdrojů;
  - neměnnost revizí a zachování nastavení vazeb;
  - platnost polí, klíčů, předchůdců a politik;
  - místní podmínky;
  - změny sdílené analýzy.

  Dvě opravy analýzy, rozpoznání kopie vlastníka a opakování po vyřazení podle názvu, byly dočasně vráceny. Testy kopie grafu a sdílené analýzy pak selhaly (23/25). Soubor se potom bajtově obnovil.

  Mimo kód obnovy se změnila jen viditelnost `XmlBackupValidation.CheckPolicy`, bez změny chování. Proto se neopakovaly sady exportu, obnovy, UI ani benchmarky.
- **Ověření D3.2.1.** Release build celého řešení prošel bez chyb a varování. `RadimHub.Tests --settings-xml-restore` prošel 16/16: 12 testů D3.2 jako regrese a čtyři nové. Nové testy pokrývají:
  - opakovaný import revize i pole s novým klíčem včetně odmítnutí odlišné dřívější kopie;
  - `absent` a přítomnou prázdnou část při nahrazení a sloučení včetně resetu v kanonické mapě;
  - kontext revize a polí politiky a seznam zdrojů feedu včetně opakovaného průchodu;
  - cyklus předchůdců na kombinovaném grafu.

  Změny se týkají jen kódu D3.2 bez produkčního použití, proto se jiné sady nespouštěly.
- **Ověření D3.2.** Release build celého řešení v uzamčeném režimu prošel bez chyb a varování. Nová sada `RadimHub.Tests --settings-xml-restore` prošla 12/12. Pokrývá:
  - stabilitu a jmenný prostor odvozených ID;
  - pravidla porovnání podle omezení;
  - kolize identit v grafu;
  - vazby podle vlastníka;
  - determinismus mapy;
  - neměnnost revizí a význam polí;
  - opakovanou kontrolu jedinečnosti;
  - zákaz tichého přesunu;
  - přesměrování a střet druhů;
  - nahrazení a kanonické kódování.

  D3.2 přidává jen nové soubory a jednu registraci testů, žádná existující cesta exportu, validace ani obnovy se nezměnila. Proto se neopakovaly regresní sady exportu, obnovy, UI ani benchmarky.
- **Ověření D3.1.** Izolované Release buildy `RadimHub.Restore.Tests` a `RadimHub.Tests` včetně Shellu a modulů prošly bez chyb a varování. `RadimHub.Restore.Tests --only SharedPlan StaleComponent InvalidComponent ComponentRollback Preview Selective Stale WriteFailure Unselected` prošel 9/9 (čtyři nové scénáře a pět regresí). Pět vybraných scénářů `--settings-integration` prošlo 5/5 (nové předání plánovače z registru do lifecycle a čtyři regrese registrace a startu). Změna se týká plánování a volitelné registrace, proto se neopakovaly ostatní regresní sady, benchmarky ani vizuální testy.
- **Známé omezení ověření D3.1.** Starší scénář `WriteFailure` při opakování občas skončil `Blocked`. Podrobná diagnostika doložila `UnauthorizedAccessException` z `File.Move` při nahrazení souboru žurnálu ve `DocumentFile.PublishBytes` během rollbacku. Tento scénář používá původní samostatné plánování, jeho revize prošly validací a cesta publikace žurnálu zůstala stejná. V běhu 9/9 prošel i `WriteFailure`. Příčina odepření přístupu na úrovni Windows zůstává neověřená. Příčinu objasnila D4.1: čerstvě zapsaný soubor krátce drží cizí proces.
- **Ověření D2.1:** cílený Release build bez chyb a varování a osm vybraných testů exportu 8/8. Schvalování automatických záloh a výkonnostní kvalifikace kontrol SQLite jsou zaznamenané u D2.1.
- **Ověření D2:** Release build řešení, `--settings-xml-export` 9/9, obálka 12/12, `v6b-policy` a verze/API 1/1. Katalog 5 957 288 bajtů UTF-8 si zachoval 510 z 510 autorských revizí. Podrobnosti a hranice čtení jsou v „Implementace SPB-07D.2“.
- **Ověření D1:** statická kontrola katalogu v14, mapovacího formátu v4, workspace, koordinátoru a zapisujících cest na `ce45086`. Dokumentace je jediná změna, proto se nespouštěl build ani regresní sady. Prototyp a kvalifikace přenosu, migrace značky, obnovy a vypuštění práce zůstávají součástí D2–D5.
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
- **Předání D4.3:** společné review D4.3, D4.4 se zahájí až potom. Výstupy testů D4.3 jsou logy `artifacts/d43-*.log`. Pracovní adresáře testů se po bězích smazaly. D4.3 nemá vydání: kopie, kapacita a inventář jsou interní, nemění formáty ani API modulů a produkční obnova, automatické zálohy i migrace v15 zůstávají neaktivní. Verze se posoudí s produkční integrací RH-050.
- **Předání:** společné review D4.1 a rozhodnutí 1–6 v části „Rozhodnutí před D4.2“. D4.2 se zahájí až potom. Výstupy D4.1 jsou v `artifacts/spb-07d4/`: diagnostický kód a patch v `diag/harness/` a pracovní adresáře testů. Testovací výstupy D3 v `artifacts/spb-07d3/` zůstávají jako referenční základ. D4.1 nemá vydání: oprava sdílené publikace a koordinátoru je interní, nemění formáty ani API modulů a produkční obnova zůstává neaktivní. Verze se posoudí s produkční integrací RH-050. Původní předání D3: K opakování ověření použijte Release build `RadimHub.Tests` s přepínači `--settings-xml-restore` a `--settings-xml-export` a `RadimHub.Restore.Tests` s pracovním adresářem v `artifacts/spb-07d3/restore-tests`. Jiný počítač potřebuje nové sestavení, protože Git `artifacts/` nepřenáší. Pro D3.1–D3.6 se nové vydání nevytváří. Jde o interní plánovací kód a read-only čtení bez aktivace obnovy, bez změny formátů a bez UI. `artifacts/current/` obsahuje dosavadní sestavení.
