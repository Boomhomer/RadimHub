# SPB-V2-CLEANUP – úplný přechod na Backup V2

Pracovní větev `feature/backup-v2-cleanup` z vydaného `main` `ff96c95` (Memoir 0.1.0 vydán a sloučen 14. 12. 2026).
Průběžné commity a push jsou schváleny jen na této větvi. Bez merge, tagu, vydání a změn verzí do samostatného schválení.

## Schválené zadání (14. 12. 2026)

**Varianta A** (varianta B, úplné smazání formátu V1 a převod kvalifikačních testů na V2, schválena není):

- *Shell, UI a provoz:* z Nastavení › Zálohování zmizí karty V1 (ruční záloha, automatické zálohy, obnova). Karty V2 se
  přejmenují na „Ruční záloha“, „Automatické zálohy“ a „Obnova“. Časovač spouští jen kontrolu automatiky V2. InfoCenter
  a Domů čtou jen stav V2. Stránka Úložiště měří `Backups\V2`. Výběr archivu V1 se odmítne srozumitelnou hláškou bez zápisu.
  Odstraní se napojení V1 v `ShellComposition`. Schvalování obsahu Synapse se zachová.
- *Knihovny:* veřejné cesty V1 bez konzumenta ve V2 se odstraní nebo zúží na interní a testové použití (`ExportManualAsync`,
  `PublishCopy`, `RunIfDueAsync`, `IsDue`, `LastSuccess`, veřejné Preview/Apply obnovy V1 a delegát V1 v `RecoveryLifecycle`,
  jen po ověření konzumentů).
- *Zachovat:* registr, adaptéry, verze balíčků a validaci; kódování manifestu potřebné pro založení evidence V2;
  startovní zotavení včetně deníku V1; interní formát V1 jako podklad kvalifikačních testů; `BackupScheduleStore` jako
  neaktivní součást balíčku Shellu; export a import profilů. Uživatelská data (archivy V1, evidence, `backup-schedule.json`)
  se nemažou a stará evidence se nečte jako V2.
- *Starší nastavení:* existující konfigurace V2 beze změny. Při zapnutém plánu jen ve V1 a chybějící evidenci V2 se na kartě
  automatiky zobrazí upozornění a předvyplní interval. Retence a externí složka V1 se nepřevádějí. Nic se nezapne ani nezapíše.
- *Testování:* nejvýše 10 minut aktivního ověřování mimo sestavení. Úplný průchod V2 před změnou i po ní, jeden běh
  automatiky, nové cílené testy, export a import profilů, audit hranic, build konzumentů, vizuální kontrola (oba motivy,
  běžné i menší okno). **Výjimka z úplné předvydávací regrese schválena** ve prospěch tohoto cíleného ověření.
- *Akceptace:* jediný globální systém V2 v UI a provozu, funkční záloha a obnova všech komponent, zachované soubory a profily,
  žádný paralelní plánovač V1, Release win-x64 v `artifacts/current/`, návrh verzí a changelogů, závěrečný report zde.

## SPB-V2-CLEANUP-00 – zjednodušení ruční zálohy (prioritní blok, 14. 12. 2026)

**Zadání:** jediné tlačítko „Vytvořit zálohu“ místo „Zkontrolovat výběr“, „Posoudit obsah Synapse…“ a „Vytvořit zálohu“.
Kontroly proběhnou automaticky ve správném pořadí. Rozhodnutí se vyžádá jen tehdy, když je nutné. Trvalý checkbox
pokračování bez konceptu Calendaru zmizí. Po vytvoření se automaticky ověří integrita a zobrazí výsledek s umístěním.
Bezpečnostní kontroly zůstávají. Nejvýše 5 minut ověřování, vizuální kontrola, Release v `artifacts/current`.
Po bloku se práce zastaví; zbytek etapy až po Radimově potvrzení funkční úplné zálohy V2.

**Rozhodnutí uživatele během bloku:** výběr Synapse ve zálohovaných komponentách je souhlasem se zahrnutím jeho volného
textu, bez dialogu (dřívější dialog vypisoval celý dlouhý seznam). Riziko vysvětleno: volný text (názvy a popisy feedů,
adresy a cesty zdrojů) se uloží do nešifrovaného archivu bez dalšího dotazu. Stránka to uvádí pod výběrem, souhlas se
dál zaznamenává vázaný na přesný snímek a `Publish` ho kontroluje jako dříve.

**Realizace:**
- `ManualPage` (`src/RadimHub.Shell/BackupV2/V2Page.cs`): jedno tlačítko. Pořadí po kliknutí: uložení poznámek Memoiru →
  dotaz jen při skutečně rozepsané poznámce Calendaru (odmítnutí nic nezapíše) → kontrola výběru → zaznamenání souhlasu
  Synapse → publikace a ověření archivu (`V2Reader.VerifyAsync` už v publikaci) → výsledek „Záloha vytvořena a její
  integrita ověřena“ s názvem, velikostí a v ostré verzi s řádkem „Umístění“.
- `V2Session.Publish` beze změny: dál ověřuje výběr, revizi Calendaru, otisk a souhlas Synapse.
- Calendar: jen čtecí sonda `KalendarModule.HasUnsavedNote` (rozepsaný neuložený text v editoru), napojená v `ShellComposition`.
- `V2Session.XmlApproved`: produkce se neptá znovu pro již schválený snímek.

## Hlavní rozsah – varianta A (14. 12. 2026)

Pokračování po Radimově potvrzení funkční ruční zálohy V2 („ok mám ruční zálohu, můžeme pokračovat“).

**Shell a UI**
- Nastavení › Zálohování má jen tři karty V2: „Ruční záloha“, „Automatické zálohy“, „Obnova“ (`V2Live.Pages`,
  `SettingsBackups`). Stránka obnovy V1 (`SettingsRestore`) a běh obnovy V1 (`SettingsRestoreRunner`) odstraněny; bez stránek
  V2 (izolovaný hostitel) karta jen oznámí, že zálohování není dostupné.
- `ShellBackupScheduler` je jen časovač kontroly automatiky V2 (žádný plán V1, žádné hlášení evidence V1). Schvalování
  obsahu Synapse (`SettingsXmlApproval`) zachováno.
- Domů a InfoCenter čtou jen stav automatiky V2 (`BackupReading(Status, Verified)`: „nenastavené“, „vypnuté“,
  „zapnuté plány: N“, případně „zkontrolujte zálohy“).
- Úložiště měří `Backups\V2` (soubory `*.rhbackup`, bez pracovních souborů s tečkou); `Backups\Automatic` se neměří ani nemaže.
- Obnova odmítne archiv V1 hláškou „Starší zálohy formátu V1 (JSON) již nejsou podporovány… soubor zůstane beze změny“
  (ověření i načtení souboru), bez zápisu.
- Plán zapnutý jen ve V1 bez evidence V2: karta Automatické zálohy ho oznámí (interval, retence, externí kopie), předvyplní
  vlastní návrh s intervalem v hodinách, nic nezapne ani nezapíše; retence a externí složka se nepřevádějí
  (`V2Live.FormerPlan`, jen čtení `backup-schedule.json`; existující evidence V2 má přednost).
- `ShellComposition`: odstraněno napojení V1 (automatické zálohy V1, plánovač V1, běh obnovy V1).

**Knihovny (zúžení veřejného API V1 na interní a testové použití)**
- Backup: `BackupEngine.Validate`, `ValidateFile`, `ExportManualAsync`, `PublishCopy`; `AutomaticBackups.RunIfDueAsync`,
  `IsDue`, `LastSuccess`, `SetPinned` → `internal` (IVT doplněno pro `RadimHub.Kalendar.Tests`).
- Integration: `RecoveryLifecycle.ApplyAsync(RestorePlan…)` (V1) → `internal`. Obecný průběh pro V2 beze změny.
- Zachováno dle zadání: registr, adaptéry, validace a kódování manifestu (evidence V2), `RestoreCoordinator`/`RestorePlanner`
  (sdílené s V2, volá je Integration), startovní zotavení včetně deníku V1, interní formát V1 pro testy,
  `BackupScheduleStore` (payload Shellu), profily s exportem a importem.
- Uživatelská data se nemažou: archivy V1, `Backups\Automatic`, `backup-schedule.json` zůstávají beze změny.

**Testy (úpravy kvůli odstranění V1, žádné nové kvalifikační etapy)**
- Odstraněny testy stránek a plánovače V1: `ShellBackupLayoutTests` (`--settings-backup-ui`), V1 část `ShellBackupTests`,
  V1 části `SettingsUiTests`, publikované scénáře `replace`, `merge`, `backup-record`.
- Testy životního cyklu obnovy v produkčním Shellu (`ShellRestoreTests`) přepojeny na kartu Obnova V2 (texty V2). Druhá
  polovina testu změny Image Converteru (zastaralý plán Prismu) nemá ve V2 obdobu (Prism se obnovuje jen jako celá sada nad
  zřízenou knihovnou); zastaralý plán V2 pokrývá lab `LiveRefusals`.
- Publikovaný scénář `restart-failure` nyní prochází obnovou V2. `startup-*` připravují přerušenou obnovu interním formátem V1.
- Lab `live-visual`: tituly karet, plán V1 se 3 dny → upozornění a 72 h bez zápisu, snímky v obou motivech i v minimálním okně.
- `BoundaryAudit.Production`: doplněna produkční napojení `V2Live::set_SaveMemoir` (MEM-02C, audit dosud nebyl
  aktualizován – dříve neodhalené selhání) a `V2Session::set_CalendarDraft` (CLEANUP-00).

## Stav předání

| Blok | Stav |
|---|---|
| CLEANUP-00 | **Hotovo** (`af4f169`). Radim ověřil vytvoření ruční zálohy V2. |
| Hlavní rozsah (varianta A) | **Hotovo a vydáno 14. 12. 2026.** Etapa uzavřena, viz Report vydání. |

### Záznam bloku CLEANUP-00 (stav před hlavním rozsahem)

**Testy CLEANUP-00 (nově naměřené, autorské, izolovaný kořen `artifacts/spb-v2-cleanup/` s chráněným ACL, syntetická data;
celkem přibližně 4,5 min):**
- Build `RadimHub.Tests` (konzument Shellu i Calendaru) Release, locked restore: 0 chyb, 0 varování.
- Lab `manual` PASS (úrovně relace včetně odmítnutí bez souhlasu a bez potvrzení konceptu).
- Lab `visual` PASS: jen jedno tlačítko a žádný checkbox; Synapse ve výběru bez dotazu → záloha vznikne; rozepsaná poznámka
  Calendaru → dotaz, odmítnutí nic nezapíše; záloha bez dotazu → „Záloha vytvořena a její integrita ověřena“; CAL-R07 neúplná;
  kolize názvu nepřepíše existující soubor. Snímky obou motivů zkontrolovány (bez ořezu a překryvu).
- Lab `ui-plain` PASS.
- Publikovaný kandidát `--settings-published`: **scénář V2 PASS** (ruční záloha jedním kliknutím v Nastavení, výsledek s
  umístěním `Backups\V2\archives`, import, odmítnutí UNC, obnova Calendaru, restart). Celkem 7/8.
- **Známé nesouvisející selhání:** published V1 „replace“ očekává `Components.Count == 5`, od MEM-02C je registrováno 6
  komponent (Memoir). Test i stránka V1 jsou mimo diff tohoto bloku; scénář zanikne s odstraněním V1 v hlavním rozsahu.
- Úpravy testů jen kvůli změně ovládání: `LabWindow`, `PlainUi`, `ShellPublishedAcceptance` (jedno kliknutí, čekání na
  konečný výsledek místo průběžné hlášky, kontrola umístění); `LabProfile` povoluje kořen `spb-v2-cleanup`.

**Neověřeno:** menší okno a DPI nad 100 % ručního exportu (standardní okno PASS); skutečná rozepsaná poznámka v živém
Calendaru (sonda ověřena přes lab háček, samotná vlastnost je jednořádková); úplná regrese (výjimka schválena).

**Sestavení:** `artifacts/current/` = Release win-x64 framework-dependent bez symbolů z pracovního stromu tohoto commitu,
236 souborů, Shell 0.9.0, `RadimHub.Shell.dll` SHA-256 `37555105…A4E6FF61`. Před výměnou neběžel žádný proces RadimHubu ani
XmlWorkeru. Git `artifacts/` nepřenáší; jiný počítač potřebuje nové sestavení.

**Verze:** beze změny (podle zadání). Návrh pro závěr etapy: Shell (změna UI ruční zálohy) a Calendar (nová čtecí
vlastnost `HasUnsavedNote`, PATCH) se posoudí společně s hlavním rozsahem.

**Stav živého profilu (tento počítač, jen čtení):** bez plánu V1, bez `Backups\Automatic`, bez archivů a evidence V2 –
**žádná globální záloha**. Další krok: Radim vytvoří a ověří úplnou zálohu V2 v `artifacts/current/RadimHub.Shell.exe`
(Nastavení › Zálohování › Ruční záloha V2 › Vytvořit zálohu) a potvrdí pokračování hlavním rozsahem.

## Závěrečný report

**Testy hlavního rozsahu (nově naměřené, izolované kořeny v `artifacts/spb-v2-cleanup/` a dočasné složky, syntetická data;
aktivně přibližně 6,5 min, v rozpočtu 10 min):**
- Build: `RadimHub.Shell` Release 0 chyb, 0 varování; konzumenti `RadimHub.Backup.Tests`, `RadimHub.Restore.Tests`,
  `RadimHub.Backup.Compatibility.Tests`, `RadimHub.Kalendar.Tests`, `RadimHub.Profiles.Tests` a `RadimHub.Tests` 0 chyb.
- `--settings-composition` (start, zotavení, 8 testů obnovy přes kartu Obnova V2, Úložiště `Backups\V2`): 14/14 PASS
  (první běh 12/14 – dva rozdíly textů a Prism viz výše, po úpravě testů obě PASS).
- `--settings-ui` (profily: CRUD, export, import, výzvy konceptu) 1/1 PASS; `--settings-integration` 15/15 PASS.
- Lab `live` PASS: registrace, úplný průchod ruční záloha → ověření → náhled → obnova → restart → nástupce, import a
  odmítnutí V1/poškozeného/UNC souboru, odmítnutí, **automatika V2 spuštěná háčkem časovače vytvořila zálohu**, evidence V1
  bajtově beze změny, havárie a zotavení.
- Lab `live-visual` PASS (48 snímků; upozornění na plán V1, předvyplněných 72 h, nic nezapsáno), lab `boundary` PASS, `draft` PASS.
- `--radimnexus` (stavy přehledu Domů, deaktivace, zavření, snímky) 4/4 PASS.
- Publikovaný kandidát `--settings-published`: 5/5 PASS (`restart-failure` přes obnovu V2, `startup-recovery`,
  `startup-blocked`, `startup-acl`, `v2` – jen tři karty, ruční záloha, import, odmítnutí UNC, obnova, restart).
- Vizuální kontrola: Nastavení › Zálohování (všechny tři karty), světlý i tmavý motiv, běžné i minimální okno; Domů se stavem
  V2. Bez ořezu, překryvu a vodorovného posuvníku.

**Neprovedeno / neověřeno (výjimka z úplné regrese schválena):** úplná regresní sada; knihovní testové sady Backup/Restore/
Compatibility/Kalendar/Profiles jen sestaveny (změna je jen viditelnost API bez změny chování); DPI nad 100 %; živý profil
uživatele (jen čtení v CLEANUP-00).

**Známé drobnosti (backlog, neblokuje):** stavový řádek spojuje víceřádkový výsledek ruční zálohy bez oddělovače
(„834 BČas manifestu“) – existující chování stavového řádku; poznámka o plánu V1 zůstane na kartě do zavření Nastavení i po
založení evidence V2 (stránka se sestavuje při otevření).

**Sestavení:** `artifacts/current/` = Release win-x64 framework-dependent bez symbolů z pracovního stromu tohoto commitu,
236 souborů, Shell 0.9.0 (verze neměněny), `RadimHub.Shell.dll` SHA-256 `1A723729…39ED8D6BC`. Před výměnou neběžel žádný
proces RadimHubu ani XmlWorkeru. Git `artifacts/` nepřenáší; jiný počítač potřebuje nové sestavení.

**Návrh verzí a changelogů (neprovedeno, ke schválení):**

| Komponenta | Návrh | Důvod a text záznamu |
|---|---|---|
| Backup | 1.3.1 → **2.0.0** | Nekompatibilní: veřejné API V1 (`Validate`, `ValidateFile`, `ExportManualAsync`, `PublishCopy`, `RunIfDueAsync`, `IsDue`, `LastSuccess`, `SetPinned`) zúženo na interní. „Globální zálohy formátu V1 již nejsou veřejnou cestou; formát zůstává interně pro testy a zotavení.“ |
| Integration | 1.3.1 → **2.0.0** | Nekompatibilní: `RecoveryLifecycle.ApplyAsync(RestorePlan…)` interní. „Obnova V1 již není veřejnou cestou; obecný průběh obnovy V2 beze změny.“ |
| Shell | 0.9.0 → **0.10.0** | Nová funkce/modernizace: Backup V2 jediný systém záloh, karty bez přípony V2, ruční záloha jedním tlačítkem, upozornění na plán V1, odmítnutí archivu V1, Úložiště a Domů jen V2. |
| Calendar | 0.6.0 → **0.6.1** | Drobné rozšíření: čtecí sonda rozepsané poznámky pro dotaz před ruční zálohou. |
| Core, Restore, ostatní moduly | beze změny | Bez změn v kódu. |

**GO/NO-GO:** **GO** pro Radimovo osobní ověření `artifacts/current/RadimHub.Shell.exe`. Akceptační kritéria varianty A
splněna v rozsahu výše uvedených testů. Merge, verze, changelogy a vydání až po samostatném schválení.

**Doporučený další krok:** Radim spustí `artifacts/current/RadimHub.Shell.exe`, projde Nastavení › Zálohování (tři karty),
vytvoří ruční zálohu, případně si zkusí obnovu a nastaví automatické zálohy V2. Potom schválí verze, changelogy, merge a vydání.
Úklid `artifacts/spb-v2-cleanup/` (lab, kandidát, snímky) jen na výslovný pokyn.

## Report vydání (14. 12. 2026)

**Schválení:** Radim schválil vydání SPB-V2-CLEANUP, navržené verze a changelogy, commit, merge do `main` a push, ponechání
výjimky z úplné regrese a známých kosmetických nedostatků v backlogu a odstranění `artifacts/spb-v2-cleanup/`.

**Vydané verze** (jediný zdroj `<Version>` v csproj, záznamy v `CHANGELOG.md` komponent):

| Komponenta | Verze |
|---|---|
| Shell | 0.9.0 → 0.10.0 |
| Backup | 1.3.1 → 2.0.0 |
| Integration | 1.3.1 → 2.0.0 |
| Calendar | 0.6.0 → 0.6.1 |
| Core, Restore, Memoir a ostatní | beze změny |

**Ověření vydání (nově naměřené):** sestavení `RadimHub.Tests` Release 0 chyb a varování; test „Independent module
versions and API compatibility“ PASS (verze sestavení = csproj); verze v publikovaných DLL Shell 0.10.0, Backup 2.0.0,
Integration 2.0.0, Calendar 0.6.1. Funkční testy převzaty ze závěrečného reportu výše – kód se od nich liší jen číslem verze.
Úplná regrese neprovedena (schválená výjimka).

**Sestavení:** `artifacts/current/` = Release win-x64 framework-dependent bez symbolů z commitu vydání, 236 souborů. Před
výměnou neběžel žádný proces RadimHubu ani XmlWorkeru. Git `artifacts/` nepřenáší; jiný počítač potřebuje nové sestavení.

**Backlog (neblokující, ponecháno):** spojování víceřádkového výsledku ve stavovém řádku; poznámka o plánu V1 zůstává na
kartě do zavření Nastavení.

**Úklid:** `artifacts/spb-v2-cleanup/` (testovací sestavení, kandidáti, syntetické profily, snímky – vše regenerovatelné)
odstraněn po ověření obsahu. Etapa SPB-V2-CLEANUP je uzavřena; další vývoj se nezahajuje.
