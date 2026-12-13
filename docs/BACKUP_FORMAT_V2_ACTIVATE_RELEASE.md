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
- **Úložiště.** Všechna úložiště jsou soukromé adresáře (vlastník a SYSTEM) v datové složce RadimNexusu:
  - `Backups\V2` – ruční a importované archivy;
  - `Backups\V2-stage` – staging náhledu;
  - `Backups\Managed` – nová oddělená evidence automatických záloh V2.
  - Evidence V1 v `Backups\Automatic` zůstává beze změny. Nemigruje se a nemaže.
- **Import.**
  - Archiv mimo `Backups\V2` se nejprve ověřenou kopií zveřejní do `Backups\V2`, a to existující publikací V2 se
    shodou otisku.
  - Zdroj musí ležet na pevném místním disku.
  - Plán se váže na identitu, délku a SHA-256 ověřené kopie. Transakce ji ověřuje znovu.
- **Registrace.**
  - Sada Prism se připojuje k plánovači před startovním zotavením.
  - Pathfinder registruje lokalizovaný cíl se skutečnou cestou a produkčním mutexem, pokud dokument existuje. Jinak zůstává
    původní cíl V1, takže obnova V1 na nové instalaci dokument dál vytvoří. Pathfinder je pak ve V2 jen náhledem do
    dalšího startu.
- **Obnova.**
  - `RecoveryLifecycle.ApplyV2Async` sdílí s V1 jeden průběh: zmrazení editorů, pozastavení úloh, drain, transakci na
    sdíleném gate a blokaci po potvrzení nebo bloku.
  - Po potvrzené obnově následuje řízený restart jako u V1.
- **Automatika.**
  - Výchozí stav je bez evidence a bez plánu. Evidenci založí, plán uloží a povolí až výslovná akce uživatele.
  - Časovač Shellu po kontrole V1 spustí cyklus V2 jen při splatném povoleném plánu nebo přerušené operaci. Nikdy neběží
    souběžně s V1.
  - Retence se v produkci nevyžaduje, protože doklad obnovitelnosti lze vytvořit jen v syntetickém prostředí. Zálohy
    zůstávají chráněné a UI to vysvětluje.

## Stav předání

- **Dokončeno:**
  - převzetí;
  - kontrola repozitáře (HEAD `24884b1` = remote, `main` `30c7c6e`, čistý strom);
  - studium;
  - návrh zapojení;
  - soukromý kořen `artifacts/spb-v2-activate-release/` s ACL pro uživatele a SYSTEM.
- **Rozpracováno:** implementace produkčního zapojení.
- **Testy:** zatím žádné.
- **Další krok:** `V2Session`, `V2Live`, `RecoveryLifecycle.ApplyV2Async`, registrace a stránky v Nastavení.
