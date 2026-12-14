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

## Stav předání

| Blok | Stav |
|---|---|
| CLEANUP-00 | **Hotovo.** Release win-x64 v `artifacts/current/`. Čeká na Radimovo osobní vytvoření a ověření úplné zálohy V2. |
| Hlavní rozsah (varianta A) | **Nezahájeno.** Pokračuje se až po Radimově potvrzení. |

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
