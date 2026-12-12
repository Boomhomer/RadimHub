# Backup Format V2 – 06A a 06B

Schváleno pro feature/backup-v2 od c5beb7891de0acea1f306a7ff0ed6539ee986b6f. Výchozí strom čistý, ověřen origin. [Předání 05](BACKUP_FORMAT_V2_05.md) a [politika 02F](BACKUP_FORMAT_V2_02.md). Interně rozšířit evidenci, migraci, plánování, externí výsledky a retenci. Pouze izolovaný soukromý lokální NTFS. Veřejný V1, skutečná data, startup, UI, verze, main, vydání a etapy 07–08 beze změny. Nezávislé review odloženo.

## Pracovní politika
Automatika výchozí vypnutá. Konfigurace po opt-in po 24 h, 10 nepřipnutých, 1 GiB a archiv do 64 MiB. Kompletní ručně nebo po 14 dnech, 3 nepřipnuté, 30 GiB. Vlastní vyžaduje výslovný rozsah a limity. Napříč plány 32 GiB včetně pinů. Fyzicky nejméně 2 GiB rezervy a prostor pro nový archiv před retencí. Čas UTC, nejvýše jedno dohnání na plán, přednost konfigurace. Neúplný výsledek nenahrazuje úplný. Externí přenos neposouvá místní termín.

## Mapa V1 a změna schématu
ShellComposition vytváří AutomaticBackups a ShellBackupScheduler. Timer a ruční kontrola používají BackupScheduleStore.Load, Resolve s registrovaným výběrem, kontrolu schválení Synapse a TaskService.StartTracked. BackupEngine.EnterLocalBackup koordinuje místní capture s restore. backup-schedule.json v ShellDirectory je politika v1 do 16 KiB, výběr, interval 1–365 dnů, retence 1–100 a lokální potvrzení externí cesty. Chybějící politika znamená výchozí vypnutí. Migrace tento soubor neotevírá k zápisu. V1 automatika používá elapsed cadence od lastSuccessUtc, IsDue bez zápisu a opakovanou kontrolu pod automatic.lock. Chybějící automatic-state.json V1 chápe jako nový stav, nečitelný včetně cizí verze odmítá přes SPB-09. Retain postupuje odzadu, ignoruje pinned, ověřuje identitu a obsah přes LocalBackupFile. V1 má oddělený výsledek externí kopie.

V1 příklad struktury je version 1, lastSuccessUtc, backups s id, size (int), sha256, identity (volume a fileIndex), pinned. Zdrojem fixture je RunIfDueAsync. Nová verze stejného dokumentu obsahuje profil a identitu kořene, vlastní identitu, revizi, migraci a položky s formátem 1 nebo 2. Původní položka nemá individuální čas publikace, operation, scope ani potvrzení úplnosti. Nic z toho se nedopočítává z pořadí nebo hodin. Odvozené názvy radimhub-auto-{id:N}.json a radimhub-auto-{operation:N}.rhbackup. Starý proces v2 evidenci odmítne. Interní profil je izolovaný, downgrade, souběžné přepínání verzí a přenos evidence mezi kořeny nejsou podporovány.

## Stav předání
Rozpracováno 06A. Matice zahrnuje skutečné V1, migraci, chyby identity, verze, ACL a kapacity, pád při publikaci, pin a čtecí lease. Po GO naváže 06B.

### A1–A3
Release Shell a Backup.Tests 20/20 na Windows, včetně původních regresí V1. CA1416 v testovacích lambdách odstraněno vyčleněním platformní metody. Sedm ukončení vlastního procesu od BeforeCopy po Confirmed, každý restart dvakrát. Po samotné ochranné kopii bez intentu vyžaduje zásah. Od intentu lze pokračovat jen se shodou identit, délek, hashů a rekonstruovaných bajtů kandidáta. Původní JSON zůstává pod .managed-pre-migration.json. Přesun ve stejném adresáři NTFS se zámkem automatic.lock a krátkým DocumentFile writerem spoléhá na atomickou změnu jména mezi spolupracujícími procesy. Flush(true) souboru negarantuje trvanlivost metadat po výpadku napájení. Privátní ACL nevylučuje škodlivý proces pod týmž účtem. Neznámé pozůstatky se neuklízejí podle vzoru.

Limity 8 MiB, 4096 položek, 64 plánů, hloubka 14, 800 tisíc tokenů, text do 2048 bajtů, součet checked long. SHA obálky odhalí poškození, není autentizací. Čtení archivu vrací ověřený handle bez sdílení delete. Zbývá A4 vazba na publikaci, rozšířená matice konfliktů a GO, pak 06B. Žádné mazání v A.
