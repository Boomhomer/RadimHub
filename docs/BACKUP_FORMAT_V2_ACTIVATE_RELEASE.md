# SPB-V2-ACTIVATE-RELEASE – uživatelsky dostupné zálohy V2

Jediný zbývající implementační balík Backup V2. Navazuje na [07B-CLOSE](BACKUP_FORMAT_V2_07B_CLOSE.md) a
[08-FINAL](BACKUP_FORMAT_V2_08_FINAL.md). Větev `feature/backup-v2`, výchozí HEAD `24884b1`, `main` `30c7c6e`.

## Schválené zadání (souhrn)

Cílem je dokončit zálohy V2 v RadimNexusu tak, aby je běžný uživatel mohl používat v Nastavení. Nejde o vydání neaktivního
interního enginu. Nevznikají další etapy, plošná review ani nové produktové požadavky. Vydání schvaluje uživatel v rámci
tohoto balíku po předání funkčního kandidáta.

**Produkt**
- Osobní a pracovní desktopová aplikace. Zálohuje se nastavení, profily a skutečná uživatelská data podporovaných modulů.
- Objemy dat jsou KB–MB, výhledově jednotky GB (sbírka pohlednic přibližně 2,5 GB). Archivist se nepřidává.
- Synapse: jen konfigurace připojení a metadata, ne stažené feedy, cache ani indexy. Ochrana citlivých údajů a souhlasy
  zůstávají.
- Podporované prostředí: pevný místní svazek NTFS. NAS, SMB/UNC, výměnná média a cloud se bezpečně odmítají.
  **Změna SET-RELEASE (16. 12. 2026, schválil Radim):** cílem ruční zálohy a zdrojem importu pro obnovu smí být i místní
  výměnné médium (USB flash disk, paměťová karta) naformátované NTFS. Viz dodatek na konci dokumentu.
- Podpora V1 se neodstraňuje. Zůstává čtení V1, P-06 a CAL-R07/R09.

**Funkce**
- ruční záloha;
- načtení existující zálohy;
- náhled a potvrzená obnova;
- automatické zálohy V2 po výslovném zapnutí (opt-in);
- správa a retence v již kvalifikovaném rozsahu.

**Nepřidává se:** obecný archivátor, nové formáty, automatické GC, nové domény ani funkce timeoutu.

**Implementace**
1. *Zapojení.*
   - Minimální produkční kompozice V2 nad skutečným HubPaths a registrovanými adaptéry.
   - V2Grant a syntetické fixtures zůstávají izolované, bez výjimky pro živé cesty.
   - Logika V2 se sdílí; engine ani UI se neduplikují.
   - Produkční import nevyžaduje účtenku téže relace. Plán se váže na identitu a obsah ověřeného archivu.
2. *Obnova.*
   - Produkční cíle se registrují před startovním zotavením: skutečný pár cesty a mutexu Pathfinderu a úplná sada Prismu.
   - Zachovává se:
     - podporované režimy;
     - zámky;
     - zmrazení všech dotčených editorů;
     - drain;
     - revalidace;
     - sdílený writer gate;
     - rollback;
     - řízený restart, při kterém staré editory nepřepíšou obnovená data.
   - Prism Apply je povolen jen pro kvalifikovaný úplný Replace v3.
   - Nejistý stav se nikdy nevykazuje jako úspěch.
3. *Automatika.*
   - Výchozí stav je vypnuto. Zapíná se jen výslovným souhlasem.
   - Stejnou evidenci neplánují souběžně V1 i V2.
   - V1 historie a připnutí zůstávají, neznámá evidence se automaticky nepřepisuje ani nemaže a migrace se nevynucuje.
   - Limity a ochrana při nedostatku místa zůstávají.
   - Retence probíhá jen s platným dokladem obnovitelnosti. Bez něj zůstává ochrana a UI ji vysvětlí.
4. *Zpřístupnění.* Funkce jsou v běžném Nastavení, bez testovacího hostitele, příznaků a ruční editace souborů.

**Ověření (přiměřené)**
- Výsledky CLOSE a 08 se přebírají. Velkoobjemové testy, benchmarky ani objemová matice se neopakují.
- Nové testy používají malá syntetická data (nejvýše 16 MiB na scénář) a izolovaný HubPaths přes produkční kompozici.
- Brány P-01, P-03, P-04/06 a P-05 se ověřují cíleně. D03 a Q08 se ponechávají s doporučením akceptace.
- Další povinné kontroly:
  - aktualizovaný boundary audit;
  - build konzumentů;
  - smoke publikovaného kandidáta v izolovaném profilu;
  - vizuální kontrola změněných stavů.
- Úplná předvydávací regrese se bez souhlasu nespouští. Nepokryté části se uvedou ve finálním předání.

**Bezpečnost a Git**
- Práce probíhá jen v tomto repozitáři. Soukromý syntetický kořen je `artifacts/spb-v2-activate-release/` s ACL a odděleným
  TEMP/TMP.
- Během kvalifikace se nezapisuje do živého profilu, externího cíle ani `artifacts/current`.
- Commit a push probíhá po logických blocích na `feature/backup-v2`. Locked Release kandidát win-x64 vzniká odděleně.
- Bez výslovného souhlasu se nemění verze ani changelogy, nemerguje se a nevydává se.

## Návrh produkčního zapojení

- **Kompozice.**
  - `ShellComposition` vytváří produkční `V2Live` (namespace `RadimHub.Shell.BackupV2`) nad svým `RecoveryLifecycle`,
    `BackupEngine`, `TaskService` a `ShellRestoreEditors`.
  - `V2Grant`, `V2Context` a syntetické fixtures zůstávají beze změny izolované.
  - Stránky V2 (ruční záloha, automatické zálohy, obnova) pracují nad společnou bází `V2Session`. Laboratorní `V2Context` i
    produkční `V2Live` ji rozšiřují.
- **Úložiště.** Všechna úložiště jsou soukromé adresáře (vlastník a SYSTEM) v datové složce RadimNexusu
  `Backups\V2`. Vznikají až první akcí uživatele:
  - `Backups\V2\archives` – ruční a importované archivy;
  - `Backups\V2\stage` – staging náhledu a pracovní adresář automatiky;
  - `Backups\V2\managed` – nová oddělená evidence automatických záloh V2.
  - Pracovní adresáře evidence musí být sourozenci evidence, proto jsou všechny tři pod jedním kořenem.
  - Evidence V1 v `Backups\Automatic` zůstává beze změny. Nemigruje se a nemaže.
  - Ruční záloha V2 nemá automatickou externí kopii. Stránka uvádí cestu a doporučuje kopii na jiný disk.
- **Import („Načíst zálohu“).**
  - Archiv `.rhbackup` z pevného místního disku se zveřejní jako ověřená kopie v `Backups\V2\archives`
    (`<název>-import-<čas>.rhbackup`), existující publikací V2 se shodou otisku SHA-256.
  - UNC, síťové a neznámé svazky, výměnné médium jiné než NTFS, dokument V1 i poškozený archiv se odmítnou
    (výměnné médium NTFS je od SET-RELEASE povolené). Viditelný soubor nevznikne;
    zůstanou jen skryté záznamy protokolu publikace, jako u každé publikace V2.
  - Obnova čte jen soubor přímo v `archives`. Ověření uloží pečeť (identita, délka, SHA-256), náhled i transakce ji
    ověřují znovu. Účtenka téže relace se nevyžaduje.
- **Registrace.**
  - Sada Prism se připojuje k plánovači před startovním zotavením.
  - Pathfinder registruje lokalizovaný cíl se skutečnou cestou a produkčním mutexem, pokud dokument existuje. Jinak zůstává
    původní cíl V1, takže obnova V1 na nové instalaci dokument dál vytvoří. Pathfinder je pak ve V2 jen náhledem do
    dalšího startu.
- **Obnova.**
  - `RecoveryLifecycle.ApplyAsync<T>` (interní, obecný) sdílí s V1 jeden průběh: zmrazení editorů, pozastavení úloh, drain,
    transakci na sdíleném gate a blokaci po potvrzení nebo bloku. Veřejná metoda V1 jen deleguje.
  - Po potvrzené obnově následuje řízený restart jako u V1 (`ShellComposition.RestartAsync`).
- **Automatika.**
  - Výchozí stav je bez evidence a bez plánu. Evidenci založí, plán uloží a povolí až výslovná akce uživatele.
  - Časovač Shellu po kontrole V1 spustí cyklus V2 jen při splatném povoleném plánu nebo přerušené operaci. Nikdy neběží
    souběžně s V1.
  - Retence se v produkci neprovádí, protože doklad obnovitelnosti lze vytvořit jen v syntetickém prostředí. Odebrání i
    kvalifikace se odmítnou, zálohy zůstávají chráněné a UI to vysvětluje.
  - Rozšířená kopie do druhého cíle se v produkci nenabízí.
- **Nastavení.** Nastavení › Zálohování má za kartami V1 tři karty V2: „Ruční záloha V2“, „Automatické zálohy V2“ a
  „Obnova V2“. Stránky jsou sdílené s laboratorním oknem.

## Výsledky ověření

Všechny výsledky jsou autorské a nově naměřené 13. 12. 2026 nad zdroji `78329a9`, pokud není uvedeno jinak. Data jsou
syntetická, v řádu KB, v izolovaných kořenech pod `artifacts/spb-v2-activate-release/`.

| Oblast | Výsledek |
|---|---|
| Produkční cesta (`--backup-v2-lab live`) | PASS 6/6: registrace Prism (4 části) a Pathfinderu; ruční export → změna dat → ověření → náhled → špatné potvrzení odmítnuto → Replace Committed → zapisovatelé zavřeni → řízený restart → staré editory nic nepřepsaly → nástupce Clean; import ověřenou kopií, odmítnutí V1, poškozeného archivu, UNC a souboru mimo `archives`; zrušení a změněný zdroj po náhledu bez změny dat; automatika vypnutá bez zápisu → evidence → plán → jeden běh časovačem Shellu → nesplatný podruhé → odebrání a kvalifikace odmítnuty → pozastavení během obnovy → evidence V1 bajtově beze změny; zabití procesu v `AfterApply` → start RolledBack s vysvětlením. |
| Publikovaný kandidát (`--settings-published`) | PASS 8/8: sedm scénářů V1 (replace, merge, restart-failure, startup-recovery, startup-blocked, záznam automatiky, kopírovaný kořen) a nový scénář V2 přes UI Nastavení (ruční export, odmítnutí UNC, import, ověření, náhled, Replace Calendaru, automatický restart, nástupce s obnoveným Calendarem a nezměněnými ostatními komponentami). |
| Audit hranic | `boundary` a `audit-candidate` PASS, 4 schválené produkční vstupy, 0 neočekávaných; kandidát `RadimHub.Shell.dll` SHA-256 `9BC460BE…D48234`. |
| Regrese dotčených lab scénářů | PASS 18/18: manual, draft, preview, apply, commands, read, space, prism-set, managed, coverage, recovery, pathfinder, lifecycle, prism-context (včetně pádů), ui-plain, managed-ui, managed-ui-close, boundary. |
| Regrese konzumentů V1 | PASS 59/59: `--settings-composition` 22, `--settings-shell` 7, `--settings-rozcestnik` 14, `--settings-integration` 15, `--settings-backup-ui` 1 (5 měřítek, oba motivy). |
| Build konzumentů | RadimHub.Tests, Backup.Tests, Restore.Tests, Backup.Compatibility.Tests, Kalendar.Tests: 0 chyb, 0 varování (locked restore). |
| Vizuální kontrola | `live-visual`: 24 snímků tří karet V2, světlý a tmavý motiv, automatika vypnutá a zapnutá, horní i spodní část; snímky V2 z publikovaného kandidáta. Bez ořezu a překryvu. |

**Brány (cíleně, autorsky):**
- P-01 parser: beze změny; import i obnova čtou přes stávající `V2Reader`. Dokument V1 a poškozený archiv odmítnuty.
  Fuzz a objemové testy převzaty z CLOSE/08.
- P-03 produkční zotavení: zabití uvnitř transakce V2 produkční kompozice → RolledBack; published startup-recovery PASS.
- P-04/06: výchozí stav vypnuto, žádná migrace, evidence V1 beze změny, retence bez dokladu odmítnuta.
- P-05 prostředí: UNC odmítnuto v lab i v publikovaném EXE. Výměnná média a NAS převzaty z 08 (odmítnutí).

**Opravy nalezené během ověření:** text úlohy automatiky V2 ve stavovém řádku byl ze surových výčtů („Verified,
NotRequested“), nyní české shrnutí; poznámka ruční zálohy tvrdila rozepsanou poznámku Calendaru i bez ní, nyní
neutrální text.

## Omezení a neověřené oblasti

- Úplná předvydávací regrese NOT RUN (vyžaduje souhlas nebo výslovnou výjimku).
- Nezávislé review NOT RUN; všechny výsledky jsou autorské.
- Souhlas se Synapse v ruční záloze V2 produkční cestou NOT RUN (stejné úložiště souhlasu jako V1, ověřené v published
  replace; v lab V2 PASS).
- Karty V2 vizuálně jen ve standardní velikosti a nativním DPI; minimální okno a měřítka NOT RUN (V1 stránky PASS).
- Fyzické DPI, více monitorů, NAS, fyzická výměnná média a výpadek napájení NOT RUN (stejně jako 08).
- Ruční záloha V2 nemá externí kopii; uživatel ji kopíruje sám. Retence v produkci neprobíhá; plán po dosažení počtu
  nové zálohy nepořizuje.
- Pathfinder bez existujícího dokumentu je ve V2 jen náhledem do dalšího startu.

## Backlog (neblokující)

- Detail evidence automatiky V2 ukazuje technické názvy („Retence • Satisfied“, „manual / unknown“); sdíleno s laboratorní
  stránkou.
- Odmítnutý import zanechá skryté záznamy protokolu publikace (desítky bajtů); úklid není součástí rozsahu.

## Otázka pro nezávislou kontrolu (Ruby), pokud bude vyžadována

Diff `73ad721..78329a9 -- src` (20 souborů, +873/−216). Prosím o potvrzení: (1) `RecoveryLifecycle.ApplyAsync<T>`
zachovává průběh V1 (zmrazení, drain, gate, blokace po commitu); (2) `V2Live.Verify/ApplyAsync` váže plán na pečeť
ověřeného archivu a nejistý stav nikdy nehlásí jako úspěch; (3) `V2Live.CheckScheduledAsync` nic nespustí bez evidence
a povoleného plánu a neběží souběžně s V1; (4) registrace Pathfinderu a sady Prism před startovním zotavením.

## Stav předání

- **Dokončeno:** produkční zapojení V2 v Nastavení, import, obnova s restartem, automatika s opt-in, testy produkční
  cesty, published scénář V2, audit, vizuální kontrola, locked Release win-x64 kandidát
  `artifacts/spb-v2-activate-release/candidate/` (Git ho nepřenáší; na jiném počítači je nutné nové sestavení).
- **Rozpracováno:** nic.
- **Verdikt:** GO pro vydání uživatelsky dostupné V2 v kvalifikovaném rozsahu, bez známého závažného blokátoru, po
  rozhodnutích níže.
- **Rozhodnutí uživatele (13. 12. 2026):** D03 a Q08 přijaty; úplná předvydávací regrese přeskočena (výslovná výjimka,
  platí cílené testy výše); autorská kontrola stačí, nezávislé review se nevyžaduje; verze a changelogy schváleny.
- **Vydané verze:** Backup 1.3.0, Restore 1.1.0, Integration 1.2.0, Shell 0.7.0, Prism (ImageConverter.Module) 0.8.0,
  Rozcestník 1.16.0, Calendar 0.6.0. Core a Contracts beze změny.
- **Vydávací kandidát:** sestaven ze zdrojů `57f608e` (locked Release win-x64, `artifacts/spb-v2-activate-release/candidate/`),
  `RadimHub.Shell.dll` 0.7.0, SHA-256 `EF22A684…1A15E1E`. Nad ním: audit kandidáta PASS, published 8/8 PASS, test verzí
  PASS. Test verzí měl Shell natvrdo 0.6.0 a selhával už na `main` (Shell 0.6.1); sjednocen na 0.7.0.
- **Vydáno (13. 12. 2026, se souhlasem uživatele):** merge do `main` jako `b9b3198`. `artifacts/current` obsahuje
  Release win-x64 (framework-dependent, bez symbolů) z `b9b3198`, Shell 0.7.0, 235 souborů. Shodné sestavení prošlo
  published smoke 8/8 (V1 + V2). Na jiném počítači je potřeba nové sestavení.

## Dodatek SET-RELEASE – výměnná média NTFS (16. 12. 2026)

- **Schváleno Radimem:** úzká změna kontraktu „Podporované prostředí“ jen pro dvě cesty: cíl ruční zálohy V2 (vlastní
  složka) a zdroj importu („Načíst zálohu“) při obnově. Povoleno je místní výměnné médium (`DriveType.Removable`)
  naformátované NTFS.
- **Beze změny:** soukromá podsložka s chráněným ACL vlastníka (+ SYSTEM), držení předků proti přejmenování
  a přesměrování, identita souborů a svazku, transakční publikace se záznamy, ověření archivu, úklid jen vlastních
  záznamů (SET-R04), import jako ověřená kopie v `Backups\V2\archives` (obnova nikdy nečte přímo z média), náhled,
  ochranné body návratu, potvrzení, rollback a řízený restart.
- **Dál odmítnuto:** FAT, FAT32, exFAT a jiné systémy souborů, síťové a UNC cesty, optické a neznámé jednotky;
  automatické zálohy, zrcadlo, interní archivy a kořen obnovy zůstávají jen na pevném místním NTFS (výchozí hodnota
  `removable: false` v `PrivateBackupDirectory`, `PublishV2Async` a `SupportedDestination`).
- **Odpojení média:** souborové operace selžou, výsledek je Failed nebo Uncertain, úspěch se nehlásí a nedokončené
  záznamy zůstanou; úklid SET-R04 při chybě nic nemaže.
- **Ověření:** `RadimHub.Backup.Tests --set-r` (pravidla přes stávající seam typu a formátu svazku, publikace s příznakem
  na izolované NTFS složce, odmítnutí nesoukromé složky, úklid, opakované čtení a ověřený import, chybějící médium bez
  úspěchu) a `--backup-v2-lab set-r` (hlášky UI). **Fyzické výměnné médium nebylo ověřeno** (na zkušebním PC není);
  Radim toto omezení pro vydání přijal.
