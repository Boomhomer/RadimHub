# SPB-V2-07A • izolované nastavení a ruční obnova

Schváleno 12. 12. 2026 na feature/backup-v2, výchozí 4952d5949b8db024fc8a30578bd07be2b62e6332.
SHA-256 zadání C1720820AA29DA5236AB986A8F47D3B12C55D4B91E7E52F7E1DE4C2A5E2A02DA.
Rozhodovací report artifacts/review-spb-v2-gate07/SPB-V2_REVIEW_GATE07_Codex.md má SHA-256 3F636567694011580EE989DA16BE7A3BCBC3E05FDF49B9F9128927712D90C148.
Jeho 133/133 je historický výsledek na výchozím SHA. D03 má známý rozdíl klasifikace dvou odmítnutí.

## Zadání a mapa před změnou

Oproti výhledu v 02O je souhlas omezen na privátní syntetický NTFS profil. Bez aktivace, plánování, managed zápisů, externích přenosů, kvalifikace, migrace, retence a zásahů do produkčních dat či startupu. Žádné zapnutí přes Shell, přepínač produktu, konfiguraci ani prostředí. Žádný nový formát, engine nebo žurnál.

1. Inventarizace a izolace. Jediný vstup je testovací exe, kontext vytvoří nové oddělené adresáře a vlastní služby. Fail closed před I/O. Žádný uživatelský výběr cest.
2. Ruční záloha. Režim a celé komponenty → kontrola publikovaných dat, konceptů a souhlasu Synapse → skutečná lokální publikace → výsledek podle receipt.
3. Automatické zálohy. Pouze návrh v paměti s validací a syntetickým inventářem.
4. Obnova. Ověřit původní obsah, výběr, Merge/Replace, konflikty, návrh a případnou výslovnou omisi v novém náhledu. Změny ruší plán.
5. Samostatné potvrzení konkrétního plánu a skutečná transakce pouze nad syntetickými cíli. Zachovat recovery.
6. Integrované testy a vizuální kontrola obou motivů, malého okna, DPI, ovládání a předání. Průběžné ověřené commity na pracovní větev.

### Původní veřejný graf

- ShellComposition.Start → HubPaths, RestoreGate, RecoveryStartup.Start před editory. ShellComposition vytváří HubComponents.Providers, produkční XML store, editor freeze, SettingsAdapters, SettingsRestoreRunner, ShellBackupScheduler a sdílený TaskService. Nepřebírat živou kompozici. RecoveryLifecycle.EnterWriter chrání zápisy, veřejné ApplyAsync zajišťuje editory a restart.
- SettingsWorkspace → SettingsBackups → ManualBackupPage (uložené hodnoty, výběr, export V1), XmlApprovalSection (Review konkrétního otisku a lokální schválení), ScheduledBackupPage → RunIfDueAsync. Timer → CheckAsync → CheckCoreAsync → RunIfDueAsync. Interní CheckManagedAsync nemá veřejného volajícího.
- SettingsRestore → SettingsFiles / Validate → PrepareAsync před náhledem a znovu před Apply (neuložené editory) → plán s revizemi a volbami → runner → RestorePresentation. SettingsPage dodává řádky, motiv a ovládání, SettingsWork sleduje úlohu a cancel. V2 má vlastní doménovou vazbu PreviewV2Async, DiskRestoreWorkspace, ApplyV2. Nepoužíváme veřejný runner, dialog libovolné cesty ani QualificationWorkspace.

## Schválená politika P-06, CAL-R07 a CAL-R09

### 2.1 Předvolby P-06 (návrhový stav, automatika neaktivní)

| Režim | Rozsah | Výchozí spouštění | Kadence po budoucím opt-in | Nepřipnuté | Rozpočet plánu | Strop jednoho archivu |
|---|---|---|---|---|---|---|
| Konfigurační | deklarované obnovitelné nastavení, profily a malé strukturované položky skutečně povolených adaptérů | ruční / automatika vypnuta | 24 h | 10 | 1 GiB | 64 MiB |
| Kompletní | celý deklarovaný obnovitelný rozsah vybraných adaptérů, vč. podporovaných binárních položek | ruční | volitelně 14 dní | 3 | 30 GiB | 10 GiB |
| Vlastní | explicitní výběr podporovaných komponent a jejich skutečně dostupných rozsahů | ruční | explicitní interval | explicitní | explicitní | v mezích enginu |

GiB/MiB jsou binární, nikoli GB/MB. Celkový logický strop spravovaných plánů 32 GiB včetně pinů, historických a nejasných záznamů a rezervací; fyzická rezerva nejméně 2 GiB plus potřebný pracovní prostor podle skutečného preflightu. Rozpočty plánů jsou stropy v rámci sdílené kapacity, ne rezervace garantovaného místa. Nezaměnit maximální velikost archivu s výkonově kvalifikovaným SLA. Count nezahrnuje piny, bajty ano. Nedostatek kapacity nebo nemožnost bezpečného rolloveru znamená zastavení a viditelný důvod, ne odmazání poslední zálohy. Nová ověřená kopie a doložená obnovitelnost jsou podmínky retence; neúplná, nepřipnutá bez důkazu ani novější jen podle hodin nejsou oprávněním k výmazu. Pořadí retence je dle trvalého Sequence z HOTFIX-Q04, nikoli podle nástěnného času. Starší nečíslované položky mají neprokázané pořadí a jsou chráněny. Budoucí automatika nejvýše jeden catch-up na plán, přednost konfigurace, skutečné chyby 15/30/60 min a čtvrtá vyžaduje rozhodnutí, hold po stropu 60/120/240/480/960/1440 min max. 24 h; zrušení není selhání. Uveď jako popis budoucí politiky, nikoli aktivní službu. G07-F01/F02 a další blokátory znamenají, že aktuální implementace nesmí být prezentována jako již bezpečně zapnutelná.

Stávající V1 plány, cadence, rozsah, piny a lokální potvrzení externího cíle zachovat. Migrace pouze později samostatně schválená s ochrannou kopií a ověřením, žádný tichý upgrade/downgrade. Historická V1 evidence nemá spolehlivě doložený individuální čas, scope či úplnost; zobraz „nedoloženo“, ne datum souboru vydávané za datum pořízení. Ruční exporty mimo managed kořen a externí kopie mimo retenci. Žádné skutečné externí přenosy; návrh může vysvětlit Local First a nezávislý stav, ne nabízet funkční NAS připojení. Trvalý kvalifikační protokol ani GC sidecarů se zde nevymýšlí. Piny, editace plánů, nejasné operace a externí závazky lze vizuálně demonstrovat jen na syntetickém modelu, bez volání zapisujících cest. Neuložené změny návrhu nikdy neukládat na pozadí nebo při přepnutí motivu.

### 2.2 Rozsah a názvy

Pět současných registrovaných adaptérů: Shell, Pathfinder, Prism, Synapse, Calendar (používej skutečné stabilní ID a lokalizované názvy z registru/module info). Nepřidávej budoucí Archivist, Cookbook, Mastermind ani syntetický provider jako produkční modul. „Kompletní“ znamená celý deklarovaný rozsah vybraných adaptérů, ne celý počítač, všechny externí soubory, cache, náhledy obrázků nebo neuložený editor. Konfigurace nesmí tvrdit, že exportuje jen nastavení, pokud adaptér deklaruje širší nedělitelný rozsah. Přehled kategorií odvoď z existujícího kontraktu a skutečných položek, nikoli z názvu modulu. Pokud dnes existuje výběr pouze celých adaptérů, UI dovolí právě ten; nedělitelná závislost je vysvětlena, ne fingovaná jako samostatný checkbox. Závislé kategorie zahrnout jen explicitně a s potvrzením, jinak odmítnout. Synapse managed selection zůstává omezený a v tomto kroku se nezapíná. Ruční syntetický scénář zachová snapshot-vázaný souhlas nad volným textem XML; žádné nové trvalé schválení na živém profilu. Změna revize po souhlasu vyžaduje nové posouzení. Nevypisuj volný text XML do logů/screenshotů; použij pouze vymyšlené hodnoty.

### 2.3 CAL-R07 — neúplnost při capture a náhledu

Schvalovaná politika: při nedostupném volitelném layoutu zachovat dostupná kalendářová data dle existujícího adaptéru a vyjádřit neúplnost `calendar.layout.unreadable` (cílové ID `kalendar.workspace` dle skutečného kontraktu). UI před operací vysvětluje, že export vychází z publikovaných dat. Pokud engine vrátí ověřený lokální archiv s tímto varováním, zobraz „Záloha ověřena s upozorněním – neúplná“, samostatný důvod „Nastavení rozložení kalendáře se nepodařilo přečíst; nebylo zahrnuto“ a skutečný rozsah. Neříkej „úplná záloha“ ani neztotožňuj ověřenou integritu s úplností. Při náhledu totéž varování zachovat a ukázat. Neznámý strukturovaný kód bezpečně lokalizovat obecným textem, nepřebírat libovolnou zprávu z archivu jako instrukci. Chyba povinné položky se nesmí převést na tento benigní případ.

Budoucí automatická předvolba: `AllowIncomplete=false` jako výchozí. Explicitní volba pro kvalifikovaný CAL-R07 může být navržena samostatně s vysvětlením, že může posunout kadenci daného plánu i při chybě layoutu; nezahrnuje jiná varování, nepředstavuje úplnou zálohu a nedává oprávnění k retenci. Volba v 07A není připojena k produkčnímu plánu. Nepřepisuj kontrakt 06. Nepředpokládej další přístup k nepřečtenému cíli.

### 2.4 CAL-R09 — výslovný nový plán bez nezávislého cíle

Výchozí je odmítnutí plánu při fyzicky nepřístupném layoutu. Logicky poškozený, ale čitelný cíl zůstává v původním doménovém režimu; žádná obecná výjimka pro poškození. Jen při prokázaném doménovém kontraktu nezávislosti `kalendar.workspace` vůči `kalendar.calendar` a současném výběru kalendářových dat nabídnout explicitní akci „Připravit nový plán bez nastavení rozložení“. Nikdy ji předem nezaškrtávat, nenabízet jako univerzální ignorování chyb, nespouštět fallback automaticky. Vysvětli rozdíl mezi CAL-R07 (co v záloze chybí) a CAL-R09 (co se uživatel rozhodl v obnově neměnit). Omission rozhodnout před čtením nepřístupného cíle, nový plán i nové potvrzení, nikoli změna původního potvrzeného plánu. Ukaž vynechaný cíl, důvod, neúplnost výsledku, co se skutečně změní a co zůstává. Doménový peer musí být vybrán. Nedovol další omise ani rozšíření na povinné či závislé cíle. Vynechaný layout nemá kandidát, revizi, kapacitní krok, žurnálový krok, apply ani rollback/recovery; výsledek doložit testem přes skutečný interní engine. Neměnit živá data uživatele. Pokud je jediný dostupný opt-out API omezenější, respektuj jej; neobcházej core z UI.

## Blokace mimo rozsah (otevřené)

| ID | Riziko / rozhodnutí | Nejpozdější brána |
|---|---|---|
| G07-F01 P2 | Pozdní Reconcile může snížit rezervaci na 1 B a přijetím překročit plán i 32 GiB; ověřený intent/limit a znovu spočítat součet pod lockem, nic neodstraňovat | Před Retain/Reconcile a managed plánováním 07B |
| G07-F02 P2 | návrat UTC mezi publikací a RecordAsync blokuje profil; zachovat důkaz, sequence i nejasné časy, izolovat rozhodnutí, ostatní plány pokračují | Před scheduler/recovery rozhodováním 07B |
| Q04-F03 P3 | pozdní potvrzená operace po změně plánu nemá cestu zpět; chránit data a rezervaci | Před rozhodovacím UI 07B |
| G07-OBS01 | pozdní Reconcile staré capture nesmí bez zvláštní politiky přepsat aktuálnost, kadenci a novější chybový stav | Backup/Shell 07B |
| G07-OBS02/03 | hranice DateTimeOffset, Limit kategorie nerozlišuje všechny důvody | Před 07B, cílená sémantika |
| Q05-F01 + G07-F03 P2/P3 | izolace chráněných rootů nesmí záviset na volajícím seznamu/stringu; hardlink může změnit atribut vnějšího souboru při Dispose. Bez úpravy atributů cizího objektu; ověřit jediný link a stabilní identitu, při nejistotě ponechat | Před produkční kvalifikací, společná oprava; nevolat kvalifikaci v 07A |
| R13-F05/P-05 | UNC/SMB, dlouhé I/O pod automatic.lock a writerem, timeout a ztráta spojení | 08A před externí aktivací |
| P-06 | trvalý důkaz obnovitelnosti, bezpečný přechod V1, chráněné nečíslované záznamy, externe NeedsDecision API, sidecary, budget/Busy prezentace | 07B a před veřejnou retencí/automatikou; žádná destruktivní cesta nyní |
| R09-F01/R08-F01 | Blocked/Deferred, inventář a runbook, žádné automatické či nucené odemčení/úklid | 07B, read-only diagnostika možná až po novém schválení |
| V1 rename transient | úzký retry vlastního přesunu při doloženém konfliktu, nikoli obecné access denied | Před vydáním, samostatné schválení |
| OBS-R13-06 / D03 | gap-before-first-member odmítán Structure vs UnknownFormat; žádný fallback | Před sjednocením veřejné diagnostiky; 07A neblokuje |
| P-01/02/03/04/07 a GAP | parser a runtime, Windows/storage, velké kolekce, skutečné prostředí, transakční race, doménové adaptéry | cílené uzavření před aktivací/08, úplná předvydávací regrese v 08B |

Vlastnictví G07-F01/F02, Q04-F03 a rozpočtů má Backup, prezentaci Shell, izolaci, inventář a transakce Restore, úložiště a síť Storage s Backup, parser Backup a adaptéry příslušné moduly. Zápis rizika neznamená opravu.

## Stav předání

07A-1 dokončen. Testovací Main → BackupLab.Run → LabProfile, dva oddělené HubComponents.Providers s povinnými syntetickými HubPaths a explicitním souborem Pathfinderu, vlastní TaskService, SettingsWork, gate, lifecycle, planner a coordinator. Adresář odvozen jen od umístění testovacího buildu, nový privátní root s drženými identitami, žádný vstup cesty. Bez viditelné změny UI.

Release RadimHub.Tests včetně Shellu bez chyb a varování, --backup-v2-lab boundary PASS. Kontrola odkazů sestavení Shellu, registru, cizího adresáře, aliasů a hardlinku se zachováním sentinelu. Logy artifacts/spb-v2-07a/build-boundary.log a boundary.log. Zbývají stránky a kvalifikace 2–6.

### 07A-2 • po f4de1ee

Dokončena ruční stránka v testovací sestavě. SettingsPage a SettingsWork s privátním TaskService. Kontrola celých adaptérů, simulovaný koncept poznámky, publikovaný hash dokumentu a dočasný XmlFeedExplorerBackup.Review s novou kontrolou fingerprintu v adaptéru. Režimy jsou předvolby výběru. ExportV2InternalAsync bez externí cesty, metadata výhradně podle skutečného výsledku. Záloha není tvrzení o obnovitelnosti.

Release, scénář manual (manual3.log) ověřil všech pět adaptérů jednotlivě přes ReadInternalAsync, prázdný výběr, chybějící potvrzení konceptu, změnu dat a XML souhlasu, kolizi, zrušení, nejistotu po rename, CAL-R07, neznámý kód a povinnou chybu. Skutečné WinForms visual (v2c.log) úspěšně publikovalo běžný i neúplný archiv. Prohlédnuty čtyři snímky v visual, obě palety, 96 DPI, včetně kolize. První výstupní adresář měl zděděné ACL a byl odmítnut. Po vytvoření privátního umístění nahrazen neúplný DrawToBitmap metodou PrintWindow. Zbývají 3–6.

### 07A-3 • po ea1921c

Dokončen návrh vypnutých předvoleb. DraftPage používá pouze Registry.Select a čisté AutomaticEvidence.ValidatePlan. Přesná celočíselná pole v MiB, žádná aktivace ani ukládání. Synapse mimo nabídku, CAL-R07 výchozí zákaz. Evidence a stavy jsou příklady, bez tlačítek pro rozhodování či spuštění.

Release --backup-v2-lab draft PASS včetně horních hranic, nuly, overflow, pinů a závislostí. Visual v3.log PASS včetně porovnání souborů při změně motivu. Prohlédnuty draft, custom a inventory ve visual při 96 DPI, minimum 690 × 540 s posuvem. Zbývají 4–6.

### 07A-4 • po f3c821f

Obnova přijímá jen vlastní lokální publikace současné relace. Dictionary podle přesné cesty → receipt, identita, délka a SHA pod handle → BackupContentReader.ReadStableAsync → Planner.PreviewV2Async → kontrola vazby. Výběr, režim a volby invalidují starou vazbu. Změny sleduje FileSystemWatcher a stav náhledu doménová RequireConfirmation. Při opuštění stránky se kandidáti uvolní. Skutečné Calendar a Synapse cíle včetně komponentového validátoru. Při konkrétním odmítnutí simulovaného zámku CalendarLayoutRestoreTarget.Unavailable lze požádat o nový plán bez layoutu. Jiný druh omise UI nenabízí. Cesta konfliktu dovoluje pouze testovací umístění.

Release preview3.log PASS. Po prvním pokusu (preview.log) odstraněna chyba sondy, která zkoušela otevřít druhý plán během výlučného lease prvního. Nyní se před novým náhledem původní vždy uvolní. Ověřen Merge s konfliktem a změnou hash, Replace, odmítnutí starého potvrzení, cizí soubor, neznámé komponenty, poškozený archiv, zrušení, expirace, absence změny cíle, zamčený layout, povinný cíl a chybějící peer. Visual v4b.log PASS, skutečné UI s dvojitou kontrolou zdroje, CAL-R07, konflikt, přepočet, odmítnutí a explicitní CAL-R09, kontrola zániku při opuštění. Prohlédnuty oba motivy, 96 DPI. Zbývá potvrzení, zápis a integrovaná kvalifikace.

### 07A-5 • po 26817d6

Explicitní potvrzení váže ConfirmationHash konkrétního plánu. LabProfile kontroluje vlastníka, receipt, kořeny, identitu a umístění před RestoreCoordinator.ApplyV2. SettingsWork a soukromá TaskService blokují souběh i zavření během práce. Výsledek podle RestorePresentation, nejisté zotavení blokuje další práci.

Release apply5.log PASS. Merge i Replace s layoutem i bez něj, čtyři skutečné rollbacky přes fault seam a čtyři commity s kontrolou obsahu. Zrušení, cizí kontext, alias, hardlink, změna cíle a závislosti odmítnuty. Deferred a Blocked jsou prezentační fixture se zákazem další práce. Visual v5b.log PASS, zkontrolovány resolved, confirmed a committed. Skutečný neúplný commit Shell + Calendar po CAL-R09, dvojí klik.

První v5 a v5a odhalily nedostupnou cestu pro Prism assets a Pathfinder. ImageConverterAssetsTarget a RozcestnikRestoreTarget nesplňují MemoryPath v RestoreCoordinator.V2.cs. UI proto pro takové plány dovoluje jen náhled, ukáže seznam a vyžaduje nový explicitní výběr. Žádné tiché vynechání ani oslabení core. Vlastníci Restore a adaptéry, otevřeno před rozšířením zápisu. Zbývá 07A-6.
