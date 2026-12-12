# SPB-V2-07B-INT · interní integrace produkčních komponent V2

Pracovní větev `feature/backup-v2`. Etapa propojuje kód z 07A, 07B-RO a 07B-FIX s produkčními komponentami Shellu. Propojení je jen interní. Veřejná cesta Shellu zůstává V1. Všechny výsledky v tomto dokumentu jsou **autorské ověření** (Claude Code), nejde o nezávislé review.

## Stav předání

| Blok | Stav |
|---|---|
| INT-1 inventura a guard | hotovo (f87cc07) |
| INT-2 UI v Shellu | hotovo (85ce1fc) |
| INT-3 diagnostika nad skutečnou evidencí | hotovo (952a40f) |
| INT-4 životní cyklus | hotovo (b505811) |
| INT-5 managed tok | částečně (615866a; řízené testy a návrhy, připojení k UI a scheduleru blokováno branami) |
| INT-6 Pathfinder a Prism | částečně (8ae2b65; Pathfinder v syntetické kompozici, Prism jen návrh a apply blokováno) |
| INT-7 kandidát Release a důkazy | hotovo (17d7bca; D03 známá odchylka, není PASS) |
| INT-8 uzavření | hotovo (dokumentace, verdikt a plán 08A) |

- **Sestavení:** projekt jde sestavit. Shell i `RadimHub.Tests` v Release mají 0 chyb a 0 varování.
- **Na jiném počítači:** je potřeba nové sestavení do `artifacts/spb-v2-07b-int/build`, protože obsah `artifacts/` se nepřenáší.
- **Doporučený další krok:** cílené integrační review nových kompozičních změn (bod 1 v INT-8). Aktivace, 08A ani vydání bez dalšího souhlasu.
- **Neověřeno:** fyzické DPI nad 100 % (matice INT-7 používá syntetické měřítko při dpi=96), více monitorů, čtečka obrazovky a vysoký kontrast.

## Schválené zadání

Zdrojem je zadání `SPB-V2-07B-INTEGRATION_Codex.md` (SHA-256 `173B9CB98AB3AB4EB313CFBE91FDAA7FBDF8704647754D96A0778DBB095F445E`). Uživatel ho výslovně schválil 12. 12. 2026 jako závazné pracovní zadání. Souhlas zahrnuje autonomní realizaci INT-1 až INT-8, průběžné cílené testy, vizuální kontrolu, commity a push na `feature/backup-v2` a bezpečný WIP commit při předání.

**Rozsah:**
1. **INT-1:** inventura, mapa volání a matice schopností. Izolovaná interní kompozice bez veřejného přepínače. Odmítnutí zakázaných kontextů před vedlejšími účinky.
2. **INT-2:** UI 07A/RO přenesené do skutečného UI Shellu.
   - Znovu použije `SettingsPage`, `SettingsWork`, `RestorePresentation` a `HubButton`.
   - Produkční kód nezávisí na testech.
   - Navigace V1 se nemění.
   - Čas manifestu, čas ověření a Sequence se zobrazují odděleně. Chybějící hodnota je „nedoloženo“.
3. **INT-3:** diagnostika výhradně přes `Diagnose`, `RecoveryArtifacts.Inspect`, `InspectManaged` a `DescribeManaged`.
   - Kapacita se rozepisuje do samostatných čísel, explicitně se značí nejistota.
   - Diagnostika se neexportuje na disk.
4. **INT-4:** jeden vlastník `TaskService`, gate a scheduleru. Nejdřív recovery. Při Blocked/Deferred zůstává jen diagnostika.
   - Ověřuje se zrušení, souběh, zavření a drain.
   - Crash test ukončí vlastní podřízený proces a znovu spustí stejnou kompozici.
5. **INT-5:** managed tok jen v řízených testech přes stávající engine. Návrhy pro externí NeedsDecision, trvalé pokrytí a sidecary.
   - Bez připojení k UI či scheduleru.
   - Bez nového perzistentního protokolu a bez GC.
6. **INT-6:** Pathfinder jako znovupoužitelný doménový kontrakt z mostu BFX-6. Prism pouze návrh transakční kolekce, jeho apply zůstává blokované.
7. **INT-7:** interní kandidát Release v `artifacts/spb-v2-07b-int/`.
   - Cílená regrese.
   - Statický audit veřejného Shellu.
   - Vizuální matice Light/Dark, minimální okno a DPI 100/125/150/200 s manifestem snímků.
   - D03 zůstává známou odchylkou, nejde o PASS. Zaznamená se V1 rename 0x80070005.
8. **INT-8:** dokumentace, ROADMAP, verdikt po oblastech, zbývající rozhodnutí a malý plán 08A bez jeho spuštění.

**Zakázáno:** veřejná aktivace V2, `main`, merge/PR, force push, vydání, změny verzí a changelogů, přepis `artifacts/current`, etapa 08, skutečný NAS/SMB, skutečná migrace a retence, zápisy do živých dat a živý profil i pro srovnání. Dále subagenti, další klon nebo worktree. Testy nesmějí změnit uživatelskou konfiguraci ani plán V1.

## Výchozí stav

| Položka | Hodnota |
|---|---|
| HEAD = `origin/feature/backup-v2` (ověřeno `git ls-remote`) | `d1f118789461306ba210ff7d332b4e747da03071` |
| `main` | `9cb6c0d6546b25cfcc0610292e58e4f2df390cd2` |
| Pracovní strom | čistý, bez stashe |

**Verdikt Ruby po d1f1187 (statické review, nejde o dynamickou kvalifikaci):**
- BFX7-F01, RV-BFX-01 a RUBY-BFX-01 mají GO.
- Podmínka CONDITIONAL GO u RV-BFX-02 je splněna, takže také GO.
- Tyto nálezy etapa znovu neotevírá.

## INT-1 · mapa volání produkčního Shellu

```
Program.Main
 └ ShellRestart.WaitForPredecessor → application.Run(args)
    └ OnStartup → ShellComposition.Start(paths | AppContext IsolatedDataRoot, isolovaný soubor Pathfinderu)
       ├ RestoreGate(RecoveryStartup.LocalRoot(paths)), TaskService
       ├ HubComponents.Providers → Registry; XmlBackupApprovalStore (zápis přes Lifecycle.EnterWriter)
       ├ RecoveryLifecycle(gate, Registry, HubComponents.Required, tasks, enableRestore: true)
       └ RecoveryStartup.Start(Lifecycle) → StartupMessage / CanOpenEditors
    └ OnCreateMainForm → composition.CreateShell(rozcestnik?)
       ├ moduly Pathfinder, Prism, Synapse, Calendar (vše přes Lifecycle.EnterWriter)
       ├ ShellRestoreEditors (freeze editorů pro obnovu)
       ├ AutomaticBackups(BackupEngine V1, AutomaticBackupDirectory)
       ├ ShellBackupScheduler(ScheduleStore, automatic, …, () => Lifecycle.CanRestore)  ← jen V1 Start/timer
       ├ SettingsAdapters(…, SettingsRestoreRunner(ApplyAsync, SaveDrafts, Restart, Retire), Synthetic: false)
       └ MainForm(host, Tasks, settings, adapters, …); Shown → scheduler.Start(); FormClosed → scheduler.Dispose()
```

- **Nastavení:** `SettingsPage`, `SettingsWork` a `RestorePresentation` dostávají služby výhradně přes `SettingsAdapters`. `Synthetic: false` znamená produkční V1 obnovu.
- **Managed vstup scheduleru:** `ShellBackupScheduler.CheckManagedAsync` je od 06/R13 explicitní izolovaný vstup bez volajícího. `Start` ani timer V1 managed profil nepředávají. Statický audit to nyní hlídá, viz níže.

## INT-1 · izolovaná interní kompozice

Jádro laboratoře 07A (dříve `tests/…/LabProfile`) je nyní v Shellu jako `RadimHub.Shell.BackupV2`.

| Typ | Účel |
|---|---|
| `V2Grant` | Jediný vstup je `ForSyntheticParent(parent, fixtures)`. Rodič musí projít celou validací ještě před vznikem kompozice. |
| `V2Context` | Kompozice nad nově vytvořeným soukromým kořenem `v2int-<guid>`. |

**Validace rodiče ve `V2Grant`:** odmítnutí nastane bez jakéhokoli zápisu, pokud cesta:
- je prázdná nebo relativní;
- je UNC či má prefix `\\?\`;
- není normalizovaná, má koncový oddělovač nebo alternativní datový proud;
- překrývá se s chráněným kořenem z `HubComponents.ProtectedRoots(new HubPaths())` v kterémkoli směru;
- neprojde jako `PrivateBackupDirectory` (pevný NTFS, kotvy všech předků, vlastník je aktuální uživatel, chráněné ACL, žádní cizí principálové), nebo neodpovídá přesně své kotvě (junction, alias).

**`V2Context.Create(grant)`:**
1. Znovu ověří grant a drží kotvu rodiče.
2. Založí vlastní podsložky `source`, `target`, `archives`, `recovery`, `stage` a `managed`.
3. Sestaví registr přes `HubComponents.Providers` se zdrojovými a cílovými cestami.
4. Sestaví vlastní `TaskService`, `SettingsWork`, `RestoreGate`, `RecoveryLifecycle` a `RecoveryStartup`. Pokud start není `Clean`, kompozice skončí výjimkou.
5. Sestaví `BackupEngine` (writer z vlastního lifecycle), `RestorePlanner` a `RestoreCoordinator`.

**Co se mění a co ne:**
- **Žádný veřejný přepínač:** CLI, proměnná prostředí, konfigurace, registr, skrytá klávesa, debug build ani název složky V2 nezapnou.
- **Jediný volající je test:** `V2Context.Create` volá pouze `RadimHub.Tests` (`Lab.Create`).
- **Úkoly:** úkoly kompozice nikdy nesdílejí `TaskService` produkčního Shellu.
- **IVT:** přidán `RadimHub.Restore` → `RadimHub.Shell`, aby se interní typy obnovy mohly přesunout do Shellu. IVT `RadimHub.Backup` → `RadimHub.Shell` existoval už dříve.
- **Viditelnost není hranice:** hranici prokazuje statický audit níže.

### Statický audit hranice (`BoundaryAudit`)

**Co audit dělá:**
- Dekóduje IL všech metod Shellu mimo `RadimHub.Shell.BackupV2`, včetně vnořených, lambda a async typů. Ty se přiřazují k vnějšímu typu.
- Hlásí každý token typu, metody či pole z tohoto namespace. Rozkládá i TypeSpec, MethodSpec a rodiče MemberRef.
- Hlásí každé volání zapisujícího vstupu V2: `ExportV2InternalAsync`, `PreviewV2Async`, `ApplyV2`, `MigrateManaged`, `CaptureManagedAsync`, `DecideManagedAsync`, `RetainManagedAsync`, `PinManaged`, `ConfigureManaged`, `RunManagedAsync`, `CheckManagedAsync`, `RecoverCaptureAsync`, `TransferManagedAsync`, `Qualify` a `CreateSynthetic`.

**Výjimka `CheckManagedAsync`:**
- Jediný tolerovaný nález je `ShellBackupScheduler::CheckManagedAsync`.
- Platí jen tehdy, když ho v Shellu nic nevolá (vlastní tělo, stavový automat a lambdy se nepočítají).
- Jakmile vznikne volající, nález znovu selže. Ověřeno: bez tolerance audit metodu hlásil (`…<<CheckManagedAsync>b__0>d::MoveNext -> AutomaticBackups::CheckManagedAsync`).

**Negativní kontrola:** stejný audit nad sestavením `RadimHub.Tests` musí najít volání `Lab::Create -> V2Context::Create`.

**Změna kontraktu testu `boundary`:** dřívější podmínka 07A-1 „Shell nemá žádný MemberReference na zapisující V2 názvy“ už neplatí, protože Shell nyní legitimně obsahuje interní kompozici. Nahrazuje ji tento audit. Jde o přísnější kontrolu volání v IL místo kontroly názvů v metadatech. Ostatní kontroly testu `boundary` zůstávají beze změny:
- testy se na Shell neodkazují;
- registr;
- odmítnutí cizích identit v `RequireOwned`;
- hardlink sentinel.

### Negativní testy guardu (`boundary` → `Guard`)

Guard je odmítnut pro 14 vstupů a po každém pokusu zůstává výpis výstupní složky beze změny:

| # | Vstup |
|---|---|
| 1 | prázdná cesta |
| 2 | relativní cesta |
| 3 | koncový oddělovač |
| 4 | `\.` |
| 5 | `\\?\` |
| 6 | UNC |
| 7 | neexistující složka |
| 8 | sdílená složka s děděným ACL |
| 9 | junction na platnou soukromou složku (alias) |
| 10 | živý kořen dat |
| 11 | `live\Modules` |
| 12 | kořen disku |
| 13 | rodič živého kořene |
| 14 | úložiště Pathfinderu |

Navíc `V2Context.Create(null)` je odmítnuto. Veřejný default (Shell bez jakéhokoli vstupu do V2) prokazuje statický audit.

## INT-1 · matice schopností

**Společné vlastnosti všech řádků:**
- Ve sloupci „Syntetický vstup“ jsou jen vstupy, které existují v `V2Context`. Volat je smí jen test.
- **Guard** znamená `V2Grant` + soukromý kořen `v2int-*` + `RequireOwned` + písař vlastního lifecycle.
- **Doklad vlastnictví:** zdroj a cíl jsou uvnitř kořene, ověřeno přes `PrivateBackupDirectory` a identitu souboru.

| Schopnost | Produkční vstup před INT | Produkční vstup po INT | Syntetický vstup | Zákaz | Test | Nejpozdější brána |
|---|---|---|---|---|---|---|
| čtení / ověření archivu | V1 obnova v Nastavení | beze změny (V1) | `Verify`, `Reader.Index/Space/Journal/Inventory/Volume`, `Observe` | čtení mimo kořen | `read`, `manual`, `boundary` | INT-3 |
| export | V1 `BackupEngine` | beze změny | `Next`/`Publish` (`ExportV2InternalAsync` nad `source`) | zápis mimo `archives` | `manual` | INT-2 |
| náhled | V1 planner | beze změny | `Preview` (`PreviewV2Async`) | cizí cíl | `preview` | INT-2 |
| obnova | V1 `Lifecycle.ApplyAsync` | beze změny | `Apply` → `RestoreCoordinator.ApplyV2` nad `target` | cíl bez umístění (Pathfinder/Prism jen náhled) | `apply`, `recovery` | INT-2, INT-6 |
| plán / scheduler | V1 `ShellBackupScheduler.Start` | beze změny; `CheckManagedAsync` bez volajícího (audit) | žádný | připojení UI/scheduleru k managed | `boundary` | INT-5 (brány NeedsDecision, pokrytí, sidecary) |
| migrace | žádný | žádný | žádný v kompozici; jen managed testy | skutečná migrace | managed testy | 08 |
| pin | žádný | žádný | jen managed testy přes engine | UI | managed testy | INT-5 |
| Retain/Reconcile | žádný | žádný | jen managed testy přes engine | automatické mazání | `ManagedLateCount`, `ManagedLateDecisions` | INT-5 |
| mirror | žádný | žádný | žádný | NAS/SMB | — | 08A |
| kvalifikace | žádný | žádný | žádný | produkční kvalifikace | — | po 08A |
| retence | V1 automatické zálohy | beze změny | žádný | skutečná retence V2 | — | po INT-5 a 08 |
| úklid | žádný | žádný | žádný (evidence se ponechává) | GC, odemčení | — | po návrhu sidecarů |
| životní cyklus | `ShellComposition` (gate, lifecycle, startup) | beze změny | vlastní `RestoreGate` + `RecoveryLifecycle` + `RecoveryStartup` v `recovery` | sdílení s produkcí | `recovery`, `pathfinder` | INT-4 |

## INT-1 · ověření (autorské)

Sestavení: Release, `--artifacts-path artifacts/spb-v2-07b-int/build`, `--disable-build-servers`, `-p:RestoreLockedMode=true`, TEMP v `artifacts/spb-v2-07b-int/tmp`. Výsledek: Shell a testy mají 0 chyb a 0 varování.

| Scénář `--backup-v2-lab` | Výsledek |
|---|---|
| `boundary` | PASS. `AUDIT PASS methods=2015 internal-types=12`, dormant bez volajícího `ShellBackupScheduler::CheckManagedAsync`, `AUDIT CONTROL findings-in-test-entry=333`, `GUARD PASS refused=14` |
| `manual`, `draft`, `preview`, `apply`, `read`, `recovery`, `space` | PASS |
| `pathfinder` | PASS, včetně restartu podřízeného procesu (kód 73, kořen `v2int-*`, shodný hash) |
| `visual` | proběhl, snímky Light/Dark 100 % beze změny vzhledu (kontrola, ne vizuální přejímka) |

**Rozsah testů:**
- Do Shellu přibyly jen nové soubory v novém namespace a do Restore jeden IVT.
- Existující produkční cesty se nezměnily, což potvrzuje audit (mimo `BackupV2` žádný nový odkaz).
- Proto proběhlo sestavení všech konzumentů a cílené scénáře laboratoře. Regresní sady V1 jsou plánované v INT-7.

**Úpravy testů:**
- Mechanické přejmenování (`LabProfile` → `V2Context`/`Lab`).
- Prefix kořene `lab-` → `v2int-`.
- Změna kontraktu `boundary` popsaná výše.
- Žádný negativní test nebyl odstraněn.

## INT-2 · UI v Shellu

Stránky laboratoře jsou přesunuté (`git mv`, historie zachována) do `src/RadimHub.Shell/BackupV2`. V testech nezůstalo žádné druhé UI.

| Shell | Dříve v testech |
|---|---|
| `V2Page` (základ) a `ManualPage` | `Manual.cs`, `LabPage` |
| `DraftPage` | `DraftPage.cs` |
| `RestorePage` a `RestorePage.Apply` | `RestorePage.cs`, `LabApply.cs` |
| `DiagnosticsPage`, `SpaceView` | beze změny obsahu |
| `V2Window` | `LabWindow` bez snímkování |

**Opakovaně použité prvky Shellu:**
- `SettingsPage` jako základ stránek, včetně `PaintTree`, `ShellPalette` a `HubButton`;
- `SettingsWork` jako `V2Context.Work`;
- `RestorePresentation.Outcome` pro přesné stavy obnovy.

Služby přicházejí výhradně z `V2Context`. Produkční kód nezávisí na `RadimHub.Tests` (kontrola `boundary`). `MainForm`, `ShellComposition` ani navigace V1 se nezměnily. Statický audit hlásí stále 2015 metod mimo `BackupV2` a žádný nález.

**Testovací host:**
- Používá přímo `V2Window`.
- Snímkování (`PrintWindow`) zůstává v testech jako `LabShots.Shot`. Okno Shellu nemá vlastní snímek ani export.

**Fixtures:**
- `V2Grant.Fixtures` řídí jen prvky testovacího hostu: přepínač „Simulovat zámek cílového rozložení Calendaru“ a statické příklady evidence na stránce automatiky.
- Bez fixtures nejsou vidět ani funkční.

**CAL-R09:**
- Nabídka „Připravit nový plán bez nastavení rozložení“ už nezávisí na simulovaném zámku.
- Řídí ji nový úzký veřejný predikát `CalendarTransfer.IsLayoutUnavailable(Exception)`, který přijme jen odmítnutí `CalendarLayoutRestoreTarget.Unavailable`.
- Interní typ Calendaru tak zůstává interní. Jde o aditivní změnu modulu Calendar bez změny stávajících cest a bez změny verze (zakázáno zadáním).
- Ověření: scénář `ui-plain` drží zámek cizím handlem a `preview` testuje predikát pozitivně i negativně (`IOException` se stejnou zprávou, jiná `InvalidDataException`).

**Časy:**
- Ruční záloha i ověření archivu zobrazují tři oddělené údaje:
  - `Čas manifestu`;
  - `Ověřeno touto kontrolou` (čas dokončení kontroly v této relaci);
  - `Pořadí v evidenci`.
- Chybějící hodnota je „nedoloženo“. Ruční archiv pořadí nemá.
- Na stránce automatiky se pořadí u příkladů vždy uvádí, případně jako „nedoloženo“.
- Evidence managed záloh v diagnostice následuje v INT-3.

### INT-2 · ověření (autorské)

| Scénář | Výsledek |
|---|---|
| `ui-plain` (nový) | PASS, okno bez fixtures: žádné příklady ani simulace zámku; publikace a ověření se třemi časy; skutečný cizí zámek vede na CAL-R09 s nabídkou vynechání; po uvolnění zámku se nabízí plný plán; cíl se náhledem nezměnil |
| `visual`, `diagnostics`, `matrix` (53 snímků, 100–200 %) | PASS |
| `boundary`, `manual`, `draft`, `preview`, `apply`, `read`, `recovery`, `space`, `pathfinder` | PASS |
| sestavení `RadimHub.Kalendar.Tests` a `RadimHub.Backup.Compatibility.Tests` (konzumenti Calendaru) | 0 chyb |

**Vizuální kontrola** (snímky `plain-*`, Light/Dark 100 %):
- česká diakritika je v pořádku a časy jsou na samostatných řádcích;
- tlačítka v jedné řadě bez ořezu;
- na stránce automatiky bez fixtures žádné příklady.

**Známá vlastnost z 07A:** náhled uvádí fyzické volno testovacího svazku v bajtech. Nejde o uživatelská data, jen o stav disku.

**Kontrakty testů:**
- `ui-plain` je nový.
- `visual` a `matrix` používají `form.Context` místo `form.Lab`.
- Očekávání v testech se nezměnila, kromě nových textů časů, které stávající testy nekontrolují.

## INT-3 · diagnostika nad skutečnou evidencí

**Zdroje dat:** diagnostika čte pouze přes sondy `V2Context.Reader`:

| Sonda | Zdroj |
|---|---|
| `Journal` | `RestoreCoordinator.Diagnose` |
| `Inventory` | `RecoveryArtifacts.Inspect` |
| `Index` | `AutomaticBackups.InspectManaged` |
| `Space` | `AutomaticBackups.DescribeManaged` |
| `Volume` | volné místo svazku pro aktuálního uživatele |

**Pravidla sond:**
- Každá sonda znovu ověří vlastněný strom a vyžaduje existující `restore.lock`.
- Při nedostupnosti vrací „nezjištěno“ místo výjimky.
- Vlastní parser, oprava, migrace ani zápis neexistují.
- Diagnostika se neexportuje na disk.

**`SpaceView.Measure` (čistá funkce) vrací samostatné údaje:**
- evidováno;
- rezervováno nejasnými pořízeními;
- rezervace aktivního pořízení, tedy `ReservedCapture.Limit`, který ve `DescribeManaged` není;
- zůstatek v logickém stropu (zůstatek enginu minus aktivní rezervace, nejméně 0);
- připnuté (počet a bajty);
- nečíslované;
- historické;
- nedoložená odstranění;
- doprovodné soubory a pracovní soubory bez vazby;
- fyzické volno.

**Nejistota** je pojmenovaná zvlášť:
- neznámý výsledek aktivního pořízení;
- neznámá rezervace (aktivní pořízení bez `Limit`), kdy je zůstatek „nelze určit“;
- přesah rezervace nad zůstatek;
- nejasná pořízení;
- nedoložené odstranění;
- soubory mimo rozpočet;
- nezjištěné volno nebo volno pod rezervou 2 GiB.

**Zobrazení u každé položky:**
- `Čas manifestu` (`CapturedUtc`);
- `zapsáno do evidence` (`PublishedUtc`);
- pořadí (`Sequence`).
- Chybějící hodnota je „nedoloženo“.
- Ukázkové označení („Ukázka…“) se zobrazuje jen při `V2Context.SampleEvidence`. Skutečná evidence má nadpis „Evidence a prostor profilu“.

**Sanitizace:** výstup neobsahuje cesty, důvody z evidence (`held`, `uncertain`), identifikátory operací, profilu, migrace ani záloh a nezobrazuje výjimky.

### INT-3 · ověření (autorské)

**Scénář `space`** (rozšířen, PASS). Na stejné vzorové evidenci jako 07B-RO ověřuje:
- **Údaje:** evidováno 5 120 B, aktivní rezervace 1 024 B, zůstatek 0, připnutá 1 (1 024 B), nečíslované 2, odstranění 1, doprovodný soubor 1 (2 B), pracovní bez vazby 1, rezervace nejasných pořízení 32 GiB − 5 120 B a volno shodné se sondou.
- **Nejistota:** všech pět očekávaných položek.
- **Neznámá rezervace:** aktivní pořízení bez `Limit` dává zůstatek „nelze určit“.
- **Bez evidence:** výsledek „Prostor nelze zjistit“.
- **Bez sondy svazku:** volno „nezjištěno“.
- **Texty:** ukázkový i skutečný nadpis a oddělené časy.
- **Sanitizace:** žádná cesta kořene, důvod ani GUID.
- **Pouze čtení:** otisk stromu se nezměnil.

**Další scénáře:** `read`, `diagnostics`, `visual` a `boundary` mají PASS.

**Vizuální kontrola** snímků `terminal` a `samples` (Dark 100 %): údaje jsou na samostatných řádcích, nejistota je odrážkový seznam a nic není oříznuté.

**Kontrakty testů:** očekávání `space` („nutné rozhodnutí“, „nelze potvrdit“, „pořadí nedoloženo“) zůstala. Text „Aktivní pořízení není v rezervacích zahrnuto“ nahradil samostatný údaj rezervace aktivního pořízení. Test ten text nekontroloval.

## INT-4 · životní cyklus

**Vlastnictví:**
- Každá `V2Context` vlastní právě jeden `TaskService`, jeden `SettingsWork`, jeden `RestoreGate` s `RecoveryLifecycle` a jeden koordinátor.
- Nic z toho nesdílí s produkčním Shellem.
- Kompozice nemá scheduler. `ShellBackupScheduler` se v ní nevytváří ani nespouští, připojení scheduleru blokují brány INT-5.

**Nejdřív zotavení:**
- `RecoveryStartup.Start` běží před vytvořením enginu i stránek, a to při každém startu.
- Výsledek Blocked nebo Deferred už nevyvolá výjimku. Nastaví `Work.Blocked`, `Check()` odmítá každou operaci a `V2Window` otevře jen záložku Diagnostika.
- Diagnostika smí číst. Nic se nevynucuje, neopravuje ani neodemyká.

**`V2Context.Resume(grant, rootName)` (restart stejné kompozice):**
- Přijme jen název `v2int-` + 32 malých šestnáctkových znaků.
- **Značka identit:** při založení zapíše `v2int.identity.json` s identifikátorem profilu a identitou (svazek, index souboru) každého vlastněného adresáře.
- **Kontrola před zotavením:** při obnovení musí každý adresář být přesně tímto objektem, soukromý, bez přesměrování a s úplným počtem položek. Teprve potom běží zotavení.
- **Odmítnutí bez vedlejších účinků:** stejnojmenně znovu vytvořený adresář, chybějící nebo poškozená značka, cizí název a neexistující kořen.
- **Číslování archivů:** nový archiv nikdy nepřepíše starší název.
- **Starší archivy:** zůstávají na disku, ale nejsou zdrojem obnovy, protože doklad publikace patřil předchozí relaci. Obnova je stále jen z archivů této relace.

**Zrušení, souběh, zavření a drain:**
- Souběžná operace je odmítnuta (`SettingsWork`). Zavření okna při práci nebo čtení diagnostiky je odmítnuto (beze změny z 07A).
- `Dispose` zruší přijatou práci, ale vlastněný strom uvolní až po jejím doběhnutí (`Drained`). Běžící operace tak nikdy nepracuje nad nechráněným stromem.

### INT-4 · ověření (autorské)

Nový scénář `lifecycle` má PASS.

**Crash:**
1. Podřízený proces (`lifecycle-child`) spustí obnovu Calendaru a zastaví se po prvním kroku. Poznámky už mají jiný hash.
2. Rodič ho ukončí přes `Process.Kill(entireProcessTree)`. Žurnál zůstal.
3. `Resume` stejného kořene vrátí `RolledBack` a hash poznámek se shoduje s původním.
4. Diagnostika žurnál přečte jako Clean. Inventář zachová ověřený archiv V2 a nezařazené položky.
5. Druhý start je `Clean` a nová ruční záloha je ověřená.

**Drain:**
- Souběžná úloha je odmítnuta.
- Po `Dispose` nad běžící prací zůstává kořen držený (přejmenování selže) a `Drained` čeká.
- Po doběhnutí jsou zámky uvolněny a další operace hlásí ukončenou kompozici.

**Blocked:**
- Neověřitelný čekající žurnál dává start `Blocked`.
- `Check` i výběr zálohy jsou odmítnuty a diagnostika čte důvod.
- Okno má aktivní jen Diagnostiku a obsah složky zotavení se nezměnil.

**Odmítnutí Resume:** šest chybných názvů nevytvoří nic. Poškozená i chybějící značka jsou odmítnuty. Znovu vytvořený `stage` je odmítnut ještě před zotavením (žurnál beze změny). Po vrácení původního adresáře start projde.

**Regrese:** `boundary`, `manual`, `preview`, `apply`, `read`, `recovery`, `space`, `pathfinder`, `ui-plain`, `diagnostics` i `visual` mají PASS.

**Změna chování proti INT-1:** nečistý start dřív vyvolal výjimku, nyní otevře kompozici jen pro diagnostiku. Odpovídá to zadání INT-4. Nový root kompozice nečistý start mít nemůže.

## INT-5 · managed tok

**Připojení:**
- Managed tok běží jen v řízeném testu přes stávající `AutomaticBackups`.
- Pracuje nad enginem a writerem interní kompozice v jejím profilu `managed`.
- Okno, kompozice ani žádný scheduler managed tok nevolají.

**Statický audit (`boundary`):** nově hlídá i opačnou stranu hranice. Uvnitř `RadimHub.Shell.BackupV2` nesmí být volání zapisujícího managed vstupu:
- `MigrateManaged`, `ConfigureManaged`, `CaptureManagedAsync`, `DecideManagedAsync`, `RetainManagedAsync`;
- `PinManaged`, `RunManagedAsync`, `CheckManagedAsync`, `RecoverCaptureAsync`, `TransferManagedAsync`, `Qualify`.
- Čtení (`InspectManaged` a `DescribeManaged`) je povolené.
- Negativní kontrola: stejné pravidlo nad třídou testů najde `CaptureManagedAsync`.

### INT-5 · ověření (autorské)

Nový scénář `managed` má PASS:
1. Bez inicializace diagnostika evidenci nenajde.
2. Následuje `MigrateManaged(initialize)` a plán Shell + Calendar s Count=1 a 1 GiB.
3. **Pořízení:** první je Verified s pořadím 1 a s časem manifestu i evidence.
4. **Plný Count:** druhé pořízení vrátí `NeedsDecision` s `count-limit` a nevznikne žádný soubor.
5. **Pin:** po pinu první položky je další pořízení Verified s pořadím 2.
6. **Retence s pinem:** je `Satisfied` bez odstranění.
7. **Retence bez důkazu:** po odepnutí převyšuje starší položka Count. Retence bez důkazu obnovitelnosti (pokrytí `false`) vrátí `Blocked`, nic neodstraní a obě položky zůstanou.
8. **Diagnostika nad skutečnou evidencí:** bez textu „Ukázka“, s pořadím 1 a 2, se skutečnými časy manifestu a se samostatným údajem o připnutých.
9. **Zrušené pořízení:** s volným místem v Count nezanechá položku, rezervaci ani aktivní pořízení.

**Co se nespouští:** odstranění s úplným pokrytím je GC a do INT-5 nepatří, proto se nespouští.

### INT-5 · návrhy (bez implementace, bez nového perzistentního protokolu)

**(a) Externí NeedsDecision.**
- **Dnešní stav:** stav `MirrorState.NeedsDecision` vznikne po opakovaném selhání přenosu a `CheckManagedAsync` ho hlásí v `BlockedTransfers`. Rozhodovací vstup existuje jen pro místní nejasné operace (`DecideManagedAsync`).
- **Návrh vstupu:** `DecideTransferAsync(profile, revision, backupId, ExternalDecision)` s volbami:
  - `Retry`: znovu otevře přenos se stejným cílem a novou rezervací pokusu;
  - `KeepLocalOnly`: uzavře požadavek kopie a zachová místní zálohu;
  - `Acknowledge`: ponechá stav a jen potlačí opakované hlášení.
- **Provedení:** pod zámkem indexu, s kontrolou revize a identity cíle. Žádné mazání vzdálené kopie.
- **Retence:** položka v `NeedsDecision` zůstává chráněná, dokud rozhodnutí neproběhne.
- **UI:** zobrazí rozhodnutí až po vlastním review.
- **Testy:** souběh s `CheckManagedAsync`, změna revize, opakování, restart uprostřed zápisu rozhodnutí.

**(b) Trvalé pokrytí (důkaz obnovitelnosti).**
- **Dnešní stav:** `IManagedCoverage` dodává volající jen v paměti.
- **Doklad pokrytí:** návrh je ukládat k položce indexu doklad `{ BackupId, Sha256, Identity, VerifiedUtc, Method, EngineVersion }`.
- **Kdy doklad vzniká:** výhradně po úplném ověření `ReadStableAsync` (struktura, hashe a validace všech payloadů) nebo po zkušební obnově do izolovaného stage.
- **Kdy doklad propadá:** změnou identity, délky či hashe, novou verzí payloadu, kterou engine neumí, nebo uplynutím stáří.
- **Retence:** použije adaptér `PersistedCoverage : IManagedCoverage`, který doklad znovu ověří (identita a délka) před každým odstraněním.
- **Brána:** nejdřív review formátu, protože vyžaduje rozšíření `ManagedIndex`. V INT se proto neimplementuje.

**(c) Sidecary.**
- **Dnešní stav:** `DescribeManaged` počítá `.radimhub-v2-*` (publikační a pracovní soubory) a `.managed-*.removed` (karanténa odstranění) mimo rozpočet a jen je hlásí.
- **Klasifikace podle vazby:**
  1. publikace známé operace (index nebo otevřená rezervace) → chráněná;
  2. pracovní bez vazby → kandidát;
  3. karanténa odstranění s potvrzeným `RemovalCommitted` → kandidát.
- **Kandidát smí zaniknout jen pokud:**
  - je starší než prahová doba;
  - na jeho identitu neukazuje žurnál obnovy ani index;
  - uživatel výslovně rozhodne.
- **Bez důkazu:** soubor zůstane.
- **Režie:** zobrazovat zvlášť (už v INT-3) a započítat do fyzické rezervy, ne do logického stropu.
- **Brána:** bez GC v INT. Implementace patří do samostatné etapy po (a) a (b).

## INT-6 · Pathfinder a Prism

### Pathfinder · doménový kontrakt

Most z BFX-6 je nyní znovupoužitelný doménový typ v modulu Rozcestník: `RozcestnikLocatedRestoreTarget` (interní). Veřejná továrna je `RozcestnikTransfer.LocatedRestore(string dataFile)`. Typ zachovává doménová pravidla `RozcestnikRestoreTarget` a přidává:

- **Doložené umístění:** `IReadOnlyPreviewCapacity.LivePath`. Odhad místa pokrývá živý soubor, ochrannou kopii a publikaci.
- **Fail closed:** chybějící dokument odmítne náhled i potvrzený plán (`InvalidDataException`, srozumitelná česká zpráva). Nečte se jako prázdné úložiště.
- **Vazba identity:**
  - náhled (`Plan`) sváže identitu souboru (svazek a index) s revizí;
  - `ReadRevision` vazbu nikdy nepřepíše;
  - apply vyžaduje stejnou identitu i revizi.
- **Koordinace:** původní mutex umístění přes `RozcestnikLease`. Odmítne otevřenou nezmrazenou relaci modulu i cizího držitele.
- **Návrat a zotavení:** po restartu se vrací ověřená původní kopie. Identita z náhledu k tomu není potřeba.

**Registrace:**
- Jen v cílovém registru `V2Context` (`LocatedPathfinderProvider`).
- `HubComponents`, `ShellComposition` ani žádná produkční cesta ji nevolají (audit `boundary`).
- Zdrojový registr ponechává produkční poskytovatel.

**Viditelnost:**
- Modul potřebuje `InternalsVisibleTo` z `RadimHub.Restore` (rozhraní kapacity) a z `RadimHub.Backup` (stabilní otevření a identita souboru).
- Obě položky jsou přidané výslovně pro `Rozcestnik.Module` a nic dalšího se neotevírá.

**Verze:** verze modulu Rozcestník (1.15.0) se nemění (zakázáno zadáním). Změna je aditivní. Před vydáním je nutné ji vyhodnotit (návrh: MINOR).

**UI:** stránka obnovy už Pathfinder neoznačuje „Pouze náhled“, protože má doložené umístění. Prism zůstává jen náhledem.

**Laboratoř:** `Lab.Seed` nově zakládá vymyšlený dokument Pathfinderu ve zdroji i cíli. Bez něj by fail closed správně odmítl každý náhled s Pathfinderem.

### Pathfinder · ověření (autorské)

Scénář `pathfinder` má PASS. Běží přes plánovač, koordinátor a zotavení kompozice a v testech nezůstal žádný most. Pro Replace i Merge prošlo osm případů:

| Případ | Výsledek |
|---|---|
| rollback | vrácení beze změny dat |
| commit | zápis dat |
| identity | výměna souboru se stejným obsahem → odmítnuto |
| revision | změna obsahu → odmítnuto |
| lock | soubor bez sdílení → odmítnuto |
| open | nezmrazená relace modulu → odmítnuto |
| mutex | mutex jiného vlastníka → odmítnuto |
| missing | potvrzený plán i nový náhled odmítnuty, soubor se nevytvořil, kompozice není blokovaná |

U všech odmítnutí zůstal cílový soubor bajtově beze změny.

**Restart:**
1. Podřízený proces skončí po prvním kroku transakce.
2. Kontrolní obnova bez doloženého cíle je `Blocked`.
3. `V2Context.Resume` stejné kompozice vrátí `RolledBack` se shodným hashem.
4. Další start je `Clean`.

**Regrese:** `boundary`, `manual`, `draft`, `preview`, `apply`, `read`, `recovery`, `space`, `lifecycle`, `managed`, `ui-plain`, `diagnostics`, `visual` i `matrix` mají PASS. Snímek `resolved` ukazuje „Pouze náhled“ jen pro Prism.

### Prism · návrh transakční kolekce (apply zůstává blokované)

**Problém (audit BFX-6):**
- `ImageConverterAssetsTarget` zapisuje manifest a více blobů podle SHA.
- Očekávaná revize a ochranná kopie chrání jen manifest. Rollback může nechat nové bloby jako sirotky.
- Oprava poškozeného blobu se nemusí projevit v revizi manifestu.
- Profily na podklady navazují odkazy.

**Návrh:**
1. **Kolekce jako jeden účastník:** `IDiskTransactionTarget` nad celou knihovnou podkladů.
   - Revize = hash seřazeného seznamu `(sha, délka, identita souboru)` všech blobů + hash manifestu.
   - Preflight a kapacita počítají jen nové bloby.
2. **Zápis:**
   - nové bloby do stage stejného svazku;
   - ověření hashe;
   - publikace přejmenováním bez přepisu (blob podle SHA je neměnný);
   - nakonec záměna manifestu s ochrannou kopií.
3. **Návrat:**
   - obnovit manifest z ochranné kopie;
   - bloby publikované touto operací (seznam v žurnálu) přesunout do karantény operace, nemazat;
   - existující bloby se nikdy nemění.
4. **Závislosti:**
   - profily a pracovní plocha jsou samostatné dokumentové cíle téže transakce;
   - před apply i po restartu se znovu ověří, že každý odkaz profilu míří na blob v cílové revizi kolekce;
   - jinak se celá obnova Prismu odmítne.
5. **Poškozený blob:** hash obsahu je součástí revize. Oprava se tak projeví jako změna, kterou plán vidí a potvrzuje.
6. **Restart:**
   - žurnál nese seznam publikovaných blobů a identitu manifestu;
   - zotavení vrací manifest a karanténuje vlastní bloby;
   - při nejistotě Blocked bez mazání.

**Brána:** samostatná etapa Prism + Restore s vlastním review. V INT se nic neimplementuje, apply Prismu zůstává blokované a výběr se neomezuje novou omisí.

## INT-7 · interní kandidát Release a důkazy

Skript `artifacts/spb-v2-07b-int/run-int7.ps1` (mimo Git) sestaví všech pět testovacích projektů a kandidáta a spustí sady. Každá sada má vlastní TEMP, TMP a pracovní kořen. Výstupy jsou jen v `artifacts/spb-v2-07b-int/`, `artifacts/current` se nezměnil. Výchozí stav běhu: HEAD `8ae2b65`, v pracovním stromu jen nový scénář `audit-candidate`. SDK 10.0.405.

### Kandidát

- **Odchylka od zadání:** `dotnet publish -r win-x64` v uzamčeném režimu selže s NU1004. Zamčené soubory nemají RID a jejich změna do etapy nepatří.
- **Použitý kandidát:** Release sestavení Shellu (framework-dependent, `--artifacts-path artifacts/spb-v2-07b-int/candidate-build`, `-p:RestoreLockedMode=true`), zkopírované do `artifacts/spb-v2-07b-int/candidate`. Má 0 chyb, 0 varování a 276 souborů.
- **Otisky:**
  - `RadimHub.Shell.dll`: `9237924DBC5EAED9AC96E040689A176AB39028EACA7BAF9955FFFB8A4BA7DF4B`;
  - `RadimHub.Shell.exe`: `725D4B29DACB12B28D82B13B765474160C0A25BAE5BD9D752086CBF49757DF58`.
- **Nový scénář `audit-candidate`:** stejný audit jako `boundary`, ale nad DLL kandidáta. Odkaz na `RadimHub.Tests` není a nálezy chybějí. V `BackupV2` je 0 managed volání. Výsledek je `CANDIDATE AUDIT PASS methods=2015 internal-types=60 managed-calls=0` a jediný tolerovaný dormant je `ShellBackupScheduler::CheckManagedAsync` bez volajícího.

### Statický audit veřejného Shellu

- **Diff `d1f1187..HEAD`:** v `src/RadimHub.Shell` mimo `BackupV2` nemá žádný řádek.
- **Diff celého `src`:** 15 souborů, pouze přidané řádky (1 738):
  - nové soubory v `BackupV2`;
  - `RozcestnikLocatedRestoreTarget`;
  - továrna `RozcestnikTransfer.LocatedRestore`;
  - predikát `CalendarTransfer.IsLayoutUnavailable`;
  - tři položky `InternalsVisibleTo`.
- **Odkazy:** `git grep` nenajde mimo `BackupV2` v Shellu žádný odkaz na `BackupV2`, `V2Window` ani `V2Context`.
- **Závěr:** veřejný Shell zůstává V1, žádný přepínač neexistuje. IL audit kandidáta to potvrzuje.

### Cílená regrese (Release, autorské ověření)

| Oblast | Sada | Výsledek |
|---|---|---|
| Backup | `RadimHub.Backup.Tests` | 30/30 |
| Restore | `RadimHub.Restore.Tests` (včetně ManagedLateCount, ManagedLateDecisions) | 50/50 |
| Kompatibilita | `RadimHub.Backup.Compatibility.Tests` | PASS |
| Calendar Transfer | `--restore --only Transfer:` | 15/15 |
| V1 kompozice, start, scheduler, ruční záloha, obnova | `--settings-composition` | 22/22 (přes apphost, viz níže) |
| Settings Integration | `--settings-integration` | 15/15 |
| Settings Shell | `--settings-shell` | 7/7 |
| Synapse | XML restore 10/10, živá validace 5/5 | PASS |
| Pathfinder V1 | `--settings-rozcestnik --only SPB-07B` | 14/14 |
| Prism V1 | transfer 6/6, podklady IC-D7 3/3 | PASS |
| Laboratoř V2 | `audit-candidate`, `boundary`, `manual`, `draft`, `preview`, `apply`, `read`, `recovery`, `space`, `lifecycle`, `managed`, `pathfinder`, `ui-plain`, `diagnostics`, `visual`, `matrix` | všechny exit 0 |
| Kopie Q | `bfx7f01/harness/Q` (Q.cs 1783AA27DFB31F6B) | `findings=0 broken=0` |
| Kopie R13 | BFX-7 `final/harness/R13` | main: `controls failed: 0`; D05: 0 neočekávaných |
| R13 D03 | tamtéž | **exit 1, není PASS.** Jediný případ `gap-before-first-member` (Structure / UnknownFormat), známá odchylka OBS-R13-06 |
| Q08 V1 rename | kopie Q | OBS beze změny: `Directory.Move` s otevřeným souborem (sdílení Read, ReadWrite, ReadWrite+Delete) vrací `IOException 0x80070005`, `IsTransient=False`. Po zavření handle přesun projde. CONTROL: `UnauthorizedAccessException 0x80070005` je přechodná |

**Dvě opravy běhu (chyby skriptu, ne kódu):**
1. **SPB-07E.7:** první běh `--settings-composition` přes `dotnet <dll>` dal 21/22. Test spouští vlastní spustitelný soubor jako nástupce. Pod hostitelem `dotnet` se tak spustil `dotnet --sleep` a test selhal („The wait or the remaining arguments are wrong.“). Přes apphost `RadimHub.Tests.exe` prošlo 22/22 (log BAADF96C74357BDA). Diff etapy `ShellRestart`, `Program` ani test nemění. Skript nyní spouští `RadimHub.Tests` přes apphost.
2. **Harness Q:** první běh použil starší kopii BFX-7 `final/harness/Q`. Ta má očekávání R13-B (`Failures == 1`), které BFX7-F01 doložitelně nahradil podmínkou „Failures beze změny“, a proto dala `broken=2` u Q03-H hardlink/locked reconcile. To odpovídá záznamu v `BACKUP_FORMAT_V2_07B_FIX.md`. Platná kopie `bfx7f01/harness/Q` dala `findings=0 broken=0` (log 9D002C0CFD6E66CA): Q03-H hardlink a locked jsou CONTROL, swapped je CONTROL (cizí objekt zachován) a Q03-K je čtyřikrát EXPECTED.

**Další důkazy:**
- **Živý profil:** v živém datovém kořeni se od začátku běhu nezapsal žádný soubor (kontrola času zápisu, bez čtení obsahu). Uživatelská konfigurace ani plán V1 se nezměnily.
- **Rozsah:** etapa přidala jen nové soubory a větve, které stávající cesty nevolají (audit). Proto běžely cílené regresní sady V1 zadané v INT-7, ne kompletní sada RadimHubu.

### Vizuální kontrola

- **Manifest:** `logs/int7/screenshot-manifest.md` (SHA-256 `C09201120459CED51E6C47387CD4EE6A24741EEBA551973AC9584D337A98FE3E`). Obsahuje 81 snímků ze scénářů `ui-plain` (4), `visual` (17), `diagnostics` (7) a `matrix` (53). U všech 81 se znovu spočtený hash souboru shoduje s hashem v logu.
- **Pokrytí:**
  - Light 37 a Dark 44 snímků;
  - 100 % 45 snímků, 125/150/200 % po 12;
  - minimální okno 690 × 540 při 100 % a jeho násobky při vyšším měřítku;
  - širší okna 956 × 849, 976 × 949 a 1166 × 979.
- **DPI:** skutečné DPI je 96. Měřítka 125, 150 a 200 % jsou syntetická (`Form.Scale` a písmo). Fyzické vyšší DPI, více monitorů, čtečka obrazovky a vysoký kontrast nejsou ověřené.
- **Obsah:** snímky obsahují jen syntetická data laboratoře, žádná uživatelská data.
- **Prohlídka:**
  - `wrap` Light 100 % (minimální okno): dlouhý konflikt se zalamuje, posuvník je dosažitelný a nic není oříznuté;
  - `overview` Dark 200 %: oddělené časy UTC, samostatné údaje kapacity a čitelná diakritika.
- **Pozorování (artefakt syntetického měřítka, ne vada):** text `HubButton` je při syntetických 200 % relativně menší než okolní text. `HubButton` kreslí popisek vlastním písmem v bodech, které se při skutečném DPI přepočítá, ale `Form.Scale` při 96 dpi ho nezvětší. Jde o sdílenou komponentu V1, kterou etapa nemění. Ověření při fyzickém DPI zůstává otevřené.

## INT-8 · uzavření, verdikt a brána 08

Všechny výsledky jsou **autorské ověření** (Claude Code). Statické review Ruby platí jen ve svém původním rozsahu (BFX7-F01, RV-BFX-01/02, RUBY-BFX-01 po d1f1187) a nepřenáší se na kompozici INT.

### Skutečný diff a commity

Testovaný výchozí stav je `d1f118789461306ba210ff7d332b4e747da03071`. Diff `d1f1187..17d7bca` má 39 souborů, +2 560 a −803 řádků, a mění tyto komponenty:

| Komponenta | Soubory | Dosažitelnost před → po |
|---|---|---|
| Shell | 11 nových souborů v `src/RadimHub.Shell/BackupV2`, mimo tuto složku 0 řádků | V1 → V1. Interní kompozice je dosažitelná jen z `RadimHub.Tests` (IL audit test buildu i kandidáta) |
| Rozcestník | nový interní `RozcestnikLocatedRestoreTarget` a továrna `RozcestnikTransfer.LocatedRestore` | V1 cesty beze změny. Nový typ registruje jen `V2Context` |
| Calendar | nový predikát `CalendarTransfer.IsLayoutUnavailable` | aditivní, volá ho jen `BackupV2` |
| Backup, Restore | `InternalsVisibleTo` pro Shell a `Rozcestnik.Module` | žádná nová veřejná cesta |
| Testy | laboratoř přesunuta do Shellu, nové `PlainUi`, `LifecycleTests`, `ManagedFlowTests`, `audit-candidate`, přepsané `PathfinderTests` | žádný negativní test nebyl odstraněn |

**Commity:**

| Commit | Obsah |
|---|---|
| `f87cc07` | INT-1 |
| `85ce1fc` | INT-2 |
| `952a40f` | INT-3 |
| `b505811` | INT-4 |
| `615866a` | INT-5 |
| `8ae2b65` | INT-6 |
| `17d7bca` | INT-7 |
| commit s touto sekcí | INT-8, jen dokumentace |

Testy INT-7 běžely na `8ae2b65` s nově přidaným scénářem `audit-candidate`. Commit `17d7bca` přidal jen tento scénář (stejný kód, upravený komentář) a dokumentaci.

**Příkazy a logy:** viz INT-7 a skript `artifacts/spb-v2-07b-int/run-int7.ps1`. Logy jsou v `artifacts/spb-v2-07b-int/logs/int7/` a Git je nepřenáší. Na jiném počítači je nutné nové sestavení a nový běh skriptu.

### Stav bloků

| Blok | Stav |
|---|---|
| INT-1 | hotovo |
| INT-2 | hotovo |
| INT-3 | hotovo |
| INT-4 | hotovo |
| INT-5 | **částečně**: managed tok ověřený jen v řízeném testu a tři návrhy. Připojení k UI a scheduleru je blokované branami (a)–(c) |
| INT-6 | **částečně**: Pathfinder je hotový v syntetické kompozici. Prism je jen návrh, jeho apply je blokované chybějícím transakčním kontraktem kolekce |
| INT-7 | hotovo, s odchylkami: kandidát je build (NU1004), D03 není PASS a fyzické DPI není ověřené |
| INT-8 | hotovo (dokumentace) |

**07B jako celek není bezpodmínečně hotová.** Části blokované branami zůstávají neintegrované.

### Verdikt po oblastech (každý platí jen pro svou oblast)

| Oblast | Verdikt | Rozsah a podmínka |
|---|---|---|
| Interní ruční export | GO interně | Jen v syntetickém soukromém kořeni přes `V2Context`, bez veřejné cesty |
| Preview | GO interně | Stejný rozsah. Pathfinder s doloženým umístěním, Prism jen náhled |
| Restore pro konkrétní cíle | GO interně v syntetickém profilu pro cíle doložené scénáři: Calendar a Synapse (`apply`), Shell (`recovery`, `lifecycle`) a Pathfinder s doloženým umístěním (`pathfinder`) | Prism NO-GO. Jiné kombinace nejsou ověřené |
| Čtecí diagnostika | GO interně | Jen čtení, sanitizovaná, bez exportu |
| Lifecycle | GO interně | Nejdřív recovery, při Blocked jen diagnostika, drain a restart stejné kompozice |
| Testové managed cesty | GO jen v testech | Žádný produkční ani UI volající (audit) |
| Rozhodovací UI | NO-GO | Chybí API pro externí NeedsDecision a review |
| Plánovač (managed) | NO-GO | `CheckManagedAsync` bez volajícího. Chybí trvalá coverage a politika sidecarů |
| Migrace | NO-GO | Jen testová inicializace, skutečná migrace zakázána |
| Kvalifikace | NO-GO | Chybí produkční kvalifikační kontext |
| Retence | NO-GO | Bez trvalé coverage je výsledek Blocked. Skutečná retence zakázána |
| Mirror | NO-GO | 08A (R13-F05, P-05) |
| Pathfinder | GO interně (syntetická kompozice) | Produkční registrace NO-GO do cíleného review kompozice a souhlasu |
| Prism | NO-GO | Transakční kolekce je jen návrh |
| Veřejná V2 | NO-GO | |
| 08A / 08B | NO-GO bez dalšího souhlasu | Plán níže, nic se nespouští |
| Release | NO-GO | Verze se nemění |

### Otevřené položky: vyřešeno, nebo jen navrženo

| Položka | Stav po INT |
|---|---|
| Trvalá coverage a produkční kvalifikační kontext | jen návrh (INT-5 b). Kvalifikační kontext neexistuje |
| Externí NeedsDecision | jen návrh (INT-5 a) |
| Politika sidecarů | jen návrh (INT-5 c). Diagnostika je nově hlásí odděleně (vyřešeno jen zobrazení) |
| Skutečný Pathfinder | **nově vyřešeno** v syntetické kompozici: doménový kontrakt, fail closed, identita, koordinace, restart. Produkční registrace otevřená |
| Prism | jen návrh (INT-6) |
| R13-F05 a P-05, reálná síť | otevřeno, 08A |
| D03 (OBS-R13-06) | otevřeno, znovu doloženo jako odchylka |
| V1 rename 0x80070005 (Q08) | otevřeno, OBS beze změny |
| Fyzické DPI, mount, offline, 8.3 | otevřeno, neověřeno |
| P-01/02/03/04/07, GAP | otevřeno podle ROADMAP. INT nic z toho neuzavírá |
| CAL-R09 bez simulace | **nově vyřešeno**: nabídka vynechání podle skutečného odmítnutí (`ui-plain`) |
| Oddělené časy a pořadí | **nově vyřešeno** v UI i diagnostice |

### Zbývající rozhodnutí a kroky

| # | Krok | Vlastník | Riziko | Brána |
|---|---|---|---|---|
| 1 | Cílené integrační review nových kompozičních změn: `V2Grant`, `V2Context`, `Resume` a značka identit, `RozcestnikLocatedRestoreTarget`, IVT | nezávislý recenzent | P2: chyba guardu nebo identity by otevřela zápis mimo soukromý kořen | před jakoukoli aktivací |
| 2 | Schválit API externí NeedsDecision (INT-5 a) | uživatel + Backup | rozhodnutí bez revize nebo identity | před rozhodovacím UI |
| 3 | Schválit formát trvalé coverage (INT-5 b), rozšíření `ManagedIndex` | uživatel + Backup | retence by smazala poslední obnovitelnou kopii | před retencí a plánovačem |
| 4 | Schválit politiku sidecarů (INT-5 c) | uživatel + Backup | mazání cizího nebo publikačního souboru | před GC |
| 5 | Etapa Prism + Restore (transakční kolekce) | Prism + Restore | sirotčí bloby, nekonzistentní odkazy | před apply Prismu |
| 6 | Vyhodnotit verze při vydání (Shell, Rozcestník, Calendar) | uživatel | žádné | vydání |
| 7 | Rozhodnout publikační cestu kandidáta (RID v lock souborech, nebo build) | uživatel | rozdíl mezi buildem a publikací | před 08A |
| 8 | Souhlas se zahájením 08A | uživatel | síťová úložiště | 08A |

### Malý plán 08A (nespouští se)

**Předpoklady:**
- body 1 a 7 výše;
- samostatný souhlas uživatele;
- vyhrazený testovací NAS/SMB cíl bez uživatelských dat a izolovaný testovací účet;
- přenosné médium určené k testu.

**Rozsah:** jen kvalifikované interní scénáře nad `V2Context`, žádná veřejná cesta.
1. **Lokální baseline:** zopakovat INT-7 (`run-int7.ps1`) na stejném HEAD a ověřit, že je beze změny.
2. **R13-F05 a P-05:**
   - UNC/SMB cíl: publikace, ověření a čtení;
   - timeout a ztráta spojení během dlouhého I/O pod `automatic.lock` a writerem;
   - odpojení média;
   - jiný svazek;
   - offline cíl;
   - zkrácené názvy 8.3.
   - Očekává se fail closed bez falešné kopie.
3. **Mount a fyzické DPI:** skutečné 125/150/200 % na fyzickém monitoru a dva monitory.
4. **D03 a Q08:** rozhodnout sjednocení diagnostiky (OBS-R13-06) a klasifikaci rename.
5. **Výstup:** matice kombinací s verdiktem po kombinaci. Aktivace jen pro kvalifikované kombinace.

### Verze a vydání

Verze ani changelogy se nemění (zakázáno zadáním) a komponenty se nevydávají:
- **Shell:** nová interní kompozice je z veřejného Shellu nedosažitelná. Při vydání se doporučuje MINOR podle toho, co se zveřejní.
- **Rozcestník:** aditivní interní typ a veřejná továrna. Při vydání se doporučuje MINOR (1.15.0 → 1.16.0).
- **Calendar:** nový veřejný predikát. Při vydání se doporučuje MINOR.
- **Backup a Restore:** jen IVT, vydání nevyžadují.
