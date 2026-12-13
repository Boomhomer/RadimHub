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

| ID | Riziko / rozhodnutí | Nejpozdější brána | Vlastník | Stav |
|---|---|---|---|---|
| G07-F01 P2 | Pozdní Reconcile může snížit rezervaci na 1 B a přijetím překročit plán i 32 GiB; ověřený intent/limit a znovu spočítat součet pod lockem, nic neodstraňovat | Před Retain/Reconcile a managed plánováním 07B | Backup | otevřeno |
| G07-F02 P2 | návrat UTC mezi publikací a RecordAsync blokuje profil; zachovat důkaz, sequence i nejasné časy, izolovat rozhodnutí, ostatní plány pokračují | Před scheduler/recovery rozhodováním 07B | Backup | otevřeno |
| Q04-F03 P3 | pozdní potvrzená operace po změně plánu nemá cestu zpět; chránit data a rezervaci | Před rozhodovacím UI 07B | Backup + Shell | otevřeno |
| G07-OBS01 | pozdní Reconcile staré capture nesmí bez zvláštní politiky přepsat aktuálnost, kadenci a novější chybový stav | Backup/Shell 07B | Backup + Shell | otevřeno |
| G07-OBS02/03 | hranice DateTimeOffset, Limit kategorie nerozlišuje všechny důvody | Před 07B, cílená sémantika | Backup | otevřeno |
| Q05-F01 + G07-F03 P2/P3 | izolace chráněných rootů nesmí záviset na volajícím seznamu/stringu; hardlink může změnit atribut vnějšího souboru při Dispose. Bez úpravy atributů cizího objektu; ověřit jediný link a stabilní identitu, při nejistotě ponechat | Před produkční kvalifikací, společná oprava; nevolat kvalifikaci v 07A | Restore + Storage | otevřeno |
| R13-F05/P-05 | UNC/SMB, dlouhé I/O pod automatic.lock a writerem, timeout a ztráta spojení | 08A před externí aktivací | Storage + Backup | otevřeno |
| P-06 | trvalý důkaz obnovitelnosti, bezpečný přechod V1, chráněné nečíslované záznamy, externí NeedsDecision API, sidecary, budget/Busy prezentace | 07B a před veřejnou retencí/automatikou; žádná destruktivní cesta nyní | Backup + Shell | otevřeno |
| R09-F01/R08-F01 | Blocked/Deferred, inventář a runbook, žádné automatické či nucené odemčení/úklid | 07B, read-only diagnostika možná až po novém schválení | Restore + Shell | otevřeno |
| V1 rename transient | úzký retry vlastního přesunu při doloženém konfliktu, nikoli obecné access denied | Před vydáním, samostatné schválení | Backup | otevřeno |
| OBS-R13-06 / D03 | gap-before-first-member odmítán Structure vs UnknownFormat; žádný fallback | Před sjednocením veřejné diagnostiky; 07A neblokuje | Backup | otevřeno |
| P-01/02/03/04/07 a GAP | parser a runtime, Windows/storage, velké kolekce, skutečné prostředí, transakční race, doménové adaptéry | cílené uzavření před aktivací/08, úplná předvydávací regrese v 08B | Backup + Restore + moduly | otevřeno |
| 07A • cesty adaptérů | Pathfinder a podklady Prism bez ověřitelného umístění pro MemoryPath, jen náhled | před rozšířením zápisu | Restore + Pathfinder + Prism | otevřeno |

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

### 07A-6 • integrovaná kontrola po 51b617e

Checkpointy na feature/backup-v2 v pořadí bloků 1–5 jsou f4de1ee, ea1921c, f3c821f, 26817d6 a 51b617e. V bloku 6 se ruční změna výběru promítá do režimu Vlastní, popis Prism zahrnuje podklady, záhlaví ruční zálohy se neopakuje a stav při blokaci je nad deaktivovanými kartami. Nové testy sledují i změnu režimu po potvrzení a sentinel V1 během exportu až po Apply.

#### Spuštění na Windows

Z kořene ověřeného přes git rev-parse --show-toplevel, pevný lokální NTFS bez přesměrování, SDK .NET 10 a interaktivní plocha. Na tomto hostu je již připravený kandidát. Na jiném hostu je nutný nový build. Pro první sestavení na novém hostu použijte prázdný nový adresář uvnitř ověřeného artifacts. Pokud adresář už existuje, nepřepisujte jeho ACL.

```powershell
$ErrorActionPreference = 'Stop'
$r = Join-Path (git rev-parse --show-toplevel) 'artifacts/spb-v2-07a'
if (Test-Path -LiteralPath $r) { throw 'Použijte již ověřený kořen nebo nejprve prověřte existující data.' }
foreach ($folder in @($r, "$r/visual")) {
    New-Item -ItemType Directory -Path $folder | Out-Null
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    icacls $folder /inheritance:r /grant:r "${me}:(OI)(CI)F" "*S-1-5-18:(OI)(CI)F"
    if ($LASTEXITCODE) { throw 'ACL' }
}
New-Item -ItemType Directory -Path "$r/tmp" | Out-Null
$env:TEMP = $env:TMP = $env:RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT = "$r/tmp"
dotnet build tests/RadimHub.Tests -c Release --artifacts-path "$r/build" --disable-build-servers -p:RestoreLockedMode=true
if ($LASTEXITCODE) { throw 'Build' }
```

Příkaz pro připravený kandidát v samostatné relaci PowerShellu v kořeni repozitáře

```powershell
$r = "$pwd\artifacts\spb-v2-07a"
$env:TEMP = $env:TMP = $env:RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT = "$r\tmp"
dotnet "$r\build\bin\RadimHub.Tests\release\RadimHub.Tests.dll" --backup-v2-lab ui
```

Každé spuštění vypíše novou cestu lab-&lt;GUID&gt; pod tímto kořenem. Obsahuje source, archives, target, stage a recovery. Příklad průchodu pro zápis bez konfliktu – vyberte Calendar, zkontrolujte výběr, potvrďte uložené poznámky, vytvořte zálohu. V Obnově ověřte archiv, vyberte nahrazení, přečtěte změny, potvrďte konkrétní plán a obnovte testovací data. Pro sloučení nejdřív vyřešte rozdílnou poznámku. Nová relace nepřebírá staré soubory. Neprovádějte ruční čištění zotavení.

#### Matice ověření

Nové běhy na Windows 10.0.26300 win-x64, SDK 10.0.405, Release. Všechny níže uvedené názvy logů jsou relativní k artifacts/spb-v2-07a. Příkazy, prostředí a návratové kódy jsou v runs.txt. Přepínač --only se seznamem odděleným svislítky používá jediný argument v uvozovkách. Změny jsou omezené na testovací projekt a dokumentaci. Proto stačí cílené regrese, bez benchmarků, sítě a úplné předvydávací sady.

| Oblast | Nové výsledky a hranice důkazu |
|---|---|
| Settings | integration.log 15/15, shell.log 7/7. Startup, odklad, blokace, úlohy, předvolby, brány a cesty. Stávající testy 06 běží odděleně na vlastních fixture. Interní stránky tyto managed operace nespouštějí. |
| Veřejná V1 | composition.log 8/8 přes testovací exe a --settings-composition. Ruční export všech adaptérů, lokální souhlas, skutečná obnova přes původní UI, práce na pozadí po startu, plánovaná i ruční úloha před obnovou. |
| Publikace a transakce | publication.log 1/1 skupina s 11 body poruch a 7 ukončeními procesu. transactions.log 9/9 včetně revizí, potvrzení, claimu, zrušení, rollbacku, odkladu a omise. |
| Adaptéry | compat.log 4 hlášení PASS v jednom procesu včetně V1/V2, CAL-R07/R09 a Synapse. calendar.log 15/15 Transfer, synapse.log 10/10 revize, validation.log 5/5 kandidáti a závislosti. |
| D03 | parser.log, exit 1. Tři pozitivní kontroly a 21 odmítnutí. Jediná neshoda gap-before-first-member, přímá cesta Structure a směrovaná UnknownFormat. Obě odmítly, včetně samostatných případů chyb SHA a CRC nevybrané položky. Beze změny očekávání. |

Regrese použily nezměněný produktový kód a původní testy. Poslední úprava čitelnosti blokace a kontroly sentinelu zasáhla výhradně testovací okno a jeho sondy. V1 rename 0x80070005 se v těchto bězích neprojevil. Dřívější chyba překladu vizuálního testu CS0246 v missing-import.log byla odstraněna doplněním importu Shell.UI. Žádné dřívější selhání se nezapočítává jako úspěšný běh.

#### Finální kandidát a vizuální důkazy

- candidate-RadimHub.Shell.log a candidate-RadimHub.Tests.log, Release 0 chyb a 0 upozornění. SHA-256 zdrojů laboratoře před sestavením v candidate.csv, po běhu shoda. Diff src od 4952d59 je prázdný.
- Sedm běhů candidate-*.log, všechny exit 0. Parametr ui v příkazu výše nahraďte jednotlivě hodnotami boundary, manual, draft, preview, apply, visual a matrix. Prvních pět pokrývá bloky 1–5. Poslední dva spouštějí skutečné WinForms a ukládají PNG přes PrintWindow.
- visual/manifest.csv obsahuje 15 snímků průchodu a 37 snímků matice, ověřeno 52/52 SHA-256. Hash manifestu 1317F677B3096BD8501DF805D1A5598C0A0223521C61BA34D1935B9D89A2F7C0. Cesty PNG jsou relativní k visual. Mezivýsledky starších běhů mimo manifest nejsou finální důkaz.
- Prohlédnuty oba motivy, 690 × 540 až 1166 × 979 při skutečných 96 DPI, škálování formuláře a písem 125/150/200 % synteticky až do 1380 × 1080. Posuv, zachování volby při změně motivu, kontrola otisku souborů, fokus, dopředná a zpětná navigace přes SelectNextControl, prázdný stav, dlouhý text, práce a pokus zavřít okno. Při blokaci jsou popisky deaktivované karty v tmavém motivu málo kontrastní, důvod a pokyn jsou proto znovu čitelně nahoře. Fyzické přechody monitorů, skutečná vyšší DPI, čtečka obrazovky a vysoký kontrast neověřeny.
- Snímky fixture-* jsou ukázky prezentace včetně blokace, wrap používá dlouhý syntetický text. Snímky verified, incomplete, collision, conflict, resolved, refused, omitted, stale, confirmed a committed dokládají skutečné kroky. Stav approval ukazuje žádost o kontrolu, žádný obsah XML se nesnímá. Automatizace neodklikává souhlas v modálním dialogu. Kontrola vazby souhlasu je samostatný test.
- Původní Shell nemá referenci na laboratoř. Kontrola metadat a diffu spolu se statickou kontrolou volání ukazují, že nové stránky nespouštějí managed zápis, kvalifikaci ani přenos. Předvolby chráníme oddělením kořenů a porovnáním syntetického sentinelu. Skutečný profil se pro srovnání neotevíral. Test netvrdí odolnost proti souběžnému zásahu útočníka se stejnými právy do privátního stromu.
- Po kontrole vlastníka a přesměrování uklizen pracovní náhled a výstupy sestavení sondy přes dotnet clean. Lokální sestavení, logy a syntetické stromy včetně důkazů ponechány mimo Git.

**Verdikt 07A – CONDITIONAL GO** pro izolovaný testovací rozsah. Zápis jen pro plán s doloženým umístěním všech cílů. Pathfinder a Prism lze exportovat a prohlížet, pro zápis musí uživatel změnit výběr. Interní automatika je neaktivní. Omezení adaptéru, D03 ani G07 tím nejsou uzavřeny. Žádné vydání dotčených komponent, verze a changelogy zůstávají stejné, změnil se jen testovací host a dokumentace.

### Stav předání po 07A-6

Finální SHA testovaného kódu **489ec5295f16439be4ed740f980f5c6a407c8fbf**. Po push ověřena shoda HEAD a origin/feature/backup-v2 přes ls-remote, pracovní strom čistý. Následuje pouze tento dokumentační záznam, jeho SHA poskytne `git log -1 --format=%H -- docs/BACKUP_FORMAT_V2_07A.md`. Main při kontrole 9cb6c0d6546b25cfcc0610292e58e4f2df390cd2. Bloky 1–6 uzavřeny v uvedeném omezeném rozsahu. Žádné rozpracované zásahy do produktu.

| Rozhodnutí | Stav |
|---|---|
| 07A v laboratoři | CONDITIONAL GO s omezením umístění cílů popsaným výše |
| 07B pouze čtení | Doporučit samostatné schválení diagnostiky a návrhu životního cyklu. Nezahájeno. |
| 07B rozhodování a zápisy | NO-GO do cílených oprav, rozhodnutí o sémantice a nového review. Každé připojení vyžaduje samostatný souhlas. |
| Produkční kvalifikace | NO-GO do společné opravy Q05-F01 a G07-F03 a ověření izolace |
| Veřejná V2, externí provoz, 08A/08B, vydání, main | NO-GO. Bez PR, merge, publikace do current nebo změny verzí. |

Další krok závisí na výslovném rozhodnutí uživatele. Historické GO pro HOTFIX-Q04 nezavírá G07-F01, F02 ani F03.
