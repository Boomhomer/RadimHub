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

### A4–A5, interní GO
Na 6436017 navazuje smíšený round-trip přes skutečný publisher 03. Rezervace uvádí plán, jeho revizi, hash režimu, ID a verzí adaptérů a operation. Příklad V2 je položka formátu 2 s publishedUtc, scope, payloads (Fixture, verze 1, Supported), warnings, pinem, externím stavem a completed receiptem pro stejné ID, délku, identitu, hash a jméno. Existující pole manifestu kind a scope dostávají scheduled a příslušný režim. Ruční výchozí hodnoty a streaming zůstaly zachované.

Pořadí je privátní kořen, automatic.lock, writer RestoreGate přes engine při capture, krátké zápisy pod DocumentFile, ověření publikace a opětovné čtení stabilního archivu. Žádný Monitor přes await. Rezervace bez průkazného výsledku zůstane blokovaná. Úspěch i verified termín se vymění v jediné revizi. Nelze tedy ukončit proces mezi dvěma samostatnými zápisy. Čtyři další ukončení Reserved až Recorded s dvojím restartem, chyba před uložením, náhrada identickými bajty, zámek, souběžná změna, odkaz, hardlink, ACL, chybný intent, 5 GiB synteticky a vadné délky. Test původně četl přes odmítnutý symlink, nyní ověřuje původní cíl přímo. Hardlink přes CreateHardLinkW. Nově Backup.Tests 20/20 (backup-a4b), Shell Release OK. Zbývá scheduler, kvalifikace obnovy, retence a externí retry. Žádná fyzická retence v A.

### B1–B2
Od f75f186 interní ShellBackupScheduler.CheckManagedAsync přes TaskService, engine s Gate.EnterWriter. Aktivní V1 preference a timer beze změny. BackupScheduleStore vytváří politiku pro celé deklarované adaptéry po potvrzení závislostí. Žádné dílčí odhady kategorií ani globální snapshot. Binární registrace mimo konfiguraci. Synapse pro tento vstup blokován, bez předání důkazu souhlasu. CAL-R07 může posunout termín jen s výslovným povolením a shodným cílem. Ostatní varování zůstávají v evidenci a vyžadují zásah.

UTC interval od verified, při posunu zpět čeká na dosažení uložených časů. Po skoku dopředu jeden běh, konfigurace první, pak Guid. Run now obchází jen interval. Před startem opětovná kontrola verze plánu a adaptérů, splatnosti, kapacity včetně rezervy na zápis evidence. Po chybě 15/30/60 minut, čtvrtá blokuje. Nedostatek prostoru i na stav blokace původně hlásil neurčitý výsledek, nově NeedsDecision bez zápisu, další kontrola provede pouze preflight. Při místě na metadata se blokace uloží.

Settings Integration 14/14 po opravě (původně 13/14), Settings Shell 7/7, Backup --managed 2/2 včetně 12 pokusů o překryv. Release bez varování. Zbývá B3–B6. Před odstraněním kvalifikovat round-trip a vázat autorizaci na konkrétní důkaz.

### B3–B4
Od 3ffa462 nejprve Restore 7/7 (Managed, DiskApply, Mixed, Collection, Selective, Stale, Unselected). V1 a všechny tři režimy V2 prošly skutečným Replace syntetických Notes v odděleném cíli. ManagedCoverage přijímá pouze celý úspěšný Replace bez varování a opomenutí, váže ID, identitu, délku a SHA. Je v paměti kvalifikačního volajícího a při restartu zaniká. V1 zůstává chráněná. Žádné automatické provádění obnovy v scheduleru. Binární fixture a kolekce byly testovány v Restore zvlášť, bez oprávnění k retenci jiných dat.

ManagedRetention.Plan je čistá predikce z revize evidence, revizí plánů a dodaných důkazů. Součty jsou logické, nepotvrzují volné místo na disku. Pořadí čas UTC a ID. Počet a bajty každého plánu před společným limitem. Chráněny jsou i všechny neúplné a neprokázané záznamy. Bez řešení žádný částečný výmaz. Apply znovu počítá návrh po každém kroku pod automatic.lock a writerem restore. Ověří oba archivy, původní receipty, adaptéry a rozsah, drží náhradu a handle s DELETE na kandidátu. Zápis záměru do evidence, ověření, odstranění pod stejným handle, zavření, kontrola absence a oddělené potvrzení vázané na hash celé revize. Při shodném zbylém archivu bez potvrzení ruší pouze záměr. Absence bez důkazu, cizí soubor nebo rozpor zablokují další práci. Bez sběru osiřelých souborů.

Restore Retention a RemovalCrash 2/2 včetně pěti usmrcení pomocných procesů a dvojích restartů. Testy pinu, lease, hardlinku, ztracené a nahrazené náhrady, zámku rodiče, kapacity před i po záměru a cizího sentinelu. Backup --managed 3/3. Syntetických 1024 záznamů, 821798 B, jeden zápis a pět čtení s hashem a návrhem za 117 ms, 39298568 B celkových alokací, RSS na konci 73515008 B. Žádné fyzické velké archivy v tomto měření. Zbývá B5–B6 a finální předání.

### B5–B6 a závěrečné předání k 12. 12. 2026

Checkpointy jsou 6436017 (migrace), f75f186 (receipty), 3ffa462 (plány a Shell), 0bd3236 (obnova a retence). Závěrečný checkpoint nad 0bd3236 zahrnuje tuto zprávu, externí výsledky a integrované ověření. Jeho SHA je zjistitelné přes `git log -1 --format=%H -- docs/BACKUP_FORMAT_V2_06.md` na této větvi.

- ShellBackupScheduler.CheckManagedAsync sleduje přes TaskService jednu explicitní kontrolu. ManagedBatch rozděluje lokální výsledky, retenci, externí pokusy a dosud nevyřešená rozhodnutí. Dokončený místní zápis se nevrací zpět kvůli chybě další fáze. Rezervace přenosu je už v záznamu archivu, chrání zdroj ještě před retencí. Záznam bez přenosu má external null.
- Pending přechází do trvalého Copying. Před kopírováním se znovu ověří oba lokální receipty, obsah, identita souboru, plán, identita cílového adresáře i místo. Cesta je dodaná důvěryhodným volajícím. Přenos drží profilový zámek, writer a čtecí handle. Jde o konzervativní serializaci pouze pro krátké lokální operace. Reálné vzdálené I/O pod tímto zámkem není kvalifikováno.
- Verified má samostatný receipt. Failed a Cancelled před publikací dovolují retry stejné operace. Copying po restartu a Uncertain dovolují jen rekonciliaci. Po 15, 30 a 60 minutách nejvýše čtvrtý pokus, potom NeedsDecision. Max. 16 splatných přenosů na kontrolu. Kolize, cizí identita a nedoložený zdroj nedávají oprávnění k přepsání. Nevyřešený závazek chrání lokální archiv, včetně stavu čekajícího na člověka. Externí soubory se neuklízejí.
- Test ve skutečném Shell scheduleru přes TaskService migroval připnutý V1, ověřil odmítnutí změny pinu pod výhradním RestoreGate, dva plánované V2, dvě místní simulace externích kopií, dvě izolované obnovy a odstranění jediného oprávněného kandidáta. Původní pin i obě externí kopie zůstaly. Aktivní V1 preference se nevytvořily ani nezměnily. Neexistuje volající z veřejného startupu, timeru ani UI. Produkční úlohy ani skutečné uživatelské profily se nespouštěly.

#### Důkazy a reprodukce

Windows, privátní pevný NTFS, SDK 10.0.405, Release. Nové výsledky v pracovním stromu jednotlivých checkpointů před commitem. Závěrečné logy jsou lokální v artifacts/spb-v2-06. Na jiném stroji znovu sestavit. Pro projekt P a samostatný adresář D použít `dotnet build tests/P/P.csproj -c Release --artifacts-path artifacts/spb-v2-06/D`, pak `dotnet artifacts/spb-v2-06/D/bin/P/release/P.dll artifacts/spb-v2-06/work`. Nejprve vytvořit prázdný pracovní adresář work. Settings místo argumentu work používají přepínač uvedený níže a absolutní cestu work v TEMP, TMP a RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT.

| Projekt a rozsah | Nový výsledek |
|---|---|
| RadimHub.Backup.Tests, celý, backup-verified.log | 23/23, včetně 15 přijatých a 753 odmítnutých mutací, 11 původních failpointů publisheru a 4 jeho procesových pádů |
| RadimHub.Restore.Tests --only Managed Retention RemovalCrash DiskApply Mixed Collection Selective Stale Unselected | 9/9, restore-verified.log |
| RadimHub.Tests --settings-integration | 15/15, včetně následné změny zobrazení blokací ve výsledku interní úlohy |
| RadimHub.Tests --settings-shell | 7/7 |
| RadimHub.Backup.Compatibility.Tests | Všechny čtyři skupiny PASS, compat-final.log. Pět reálných adaptérů V1/V2, Prism 1–3, Calendar 1–2, CAL-R07/R09 a Synapse se stale, rollbackem a restartem. V plánovaném toku čtyři adaptéry a oba výsledky souhlasu CAL-R07. |
| dotnet build src/RadimHub.Shell -c Release --artifacts-path artifacts/spb-v2-06/shell | bez chyb a varování |

Nové procesové body 06 jsou 7 migračních, 4 pro místní publikaci a evidenci, 5 pro odstranění a 2 pro externí přenos. Celkem 18 ukončení vlastních procesů v jedné matici, každý s alespoň dvěma novými procesy pro rekonciliaci. Kopírování bez průkazného výsledku zůstalo neurčité, hotový externí receipt byl připojen bez druhého capture. Odděleně původní testy z 03 a kompatibilitního harnessu. Závěrečný běh 1024 záznamů při souběhu sad měl 174 ms, 42437632 B celkových alokací a koncové RSS 72192000 B. Jde o náklady včetně serializace a pěti průchodů, nikoli maximum RAM nebo propustnost archivu. Každý fyzický CheckQualified navíc provádí hash celého archivu a strukturální čtení včetně integrity položek pro cíl i náhradu.

Pozorované chyby B5–B6. Původní testovací IRestoreTarget neprokázal umístění, proto se pro izolovaný test používá DocumentRestoreTarget s kontrolou obsahu. Relativní cesta externí fixture selhala na přísném HoldDirectory (22/23), nyní je absolutní. Při souběhu sestavení kombinovaný integrační test jednou překročil 15 s. Byl rozdělen na dvě samostatné zkoušky se stejnou mezí a rozšířen o V1 a gate. Po posledním doplnění persistujících rozhodnutí byla znovu ověřena dotčená cesta v Settings Integration. Po testech dotnet clean pro pět projektů, zůstaly logy a malá ignorovaná metadata sestavení. Automatická kontrola odmítla hromadný rekurzivní úklid.

Bez celé regrese RadimHubu. Změny jsou interní, bez UI, změny formátu, streaming algoritmu, komprese, stropů 03 a transakční výměny 05. Dodatečný limit konfigurace jen zužuje výstup konkrétního volajícího. Velké fyzické testy 4/10 GiB se neopakovaly. Historických 4,0625 GiB a přírůstek RSS 25,02 MiB na 58fece1 nejsou výsledkem 06. Bez testu výpadku napájení, NAS/SMB nebo jiného svazku. Backup, Restore, Integration ani Shell se nevydávají, přibyly interní cesty za explicitním vstupem, verze a changelogy zůstaly stejné.

#### Otevřené brány

| Riziko | Stav, vlastník a nejpozdější brána |
|---|---|
| P-01 | Vlastník formátu zajistí nezávislé review parseru a profilu před stabilizací. Odloženo. |
| P-02 | Storage doloží ACL, odolnost proti výpadku a hranice dalších prostředí před širší aktivací v 08. |
| P-03 | Restore zajistí nezávislé posouzení závodů, upgrade s pending a recovery před aktivací. |
| P-04 | Calendar a Shell v 07A schválí politiku CAL-R07 a zobrazení neúplnosti, nezávislé posouzení před aktivací. |
| P-05 | Vlastník publikace kvalifikuje NAS, odpojování, jiné svazky a přenosná média v 08A. |
| P-06 | Interní politika schválená a ověřená pro vymezený profil. Vlastník Backup a uživatel před veřejnými předvolbami v 07 znovu potvrdí limity, opt-in, výjimky a postup přechodu V1. |
| P-07 | Vlastníci adaptérů zopakují historickou matici při změně payloadu, nejpozději před vydáním. |

**06A GO, 06B GO pro izolovaný rozsah.** Fyzická retence jen s aktuálním důkazem obnovy konkrétních archivů, doložena u syntetických Notes a Fake. Pro ostatní profily bez takového důkazu zákaz mazání. Zbývající nejasné stavy záměrně vyžadují zásah. Neexistuje automatický downgrade ani obecný úklid.

**07 technicky CONDITIONAL GO.** Před zahájením samostatné schválení, potvrzení P-06 a jasný postup migrace při starším procesu. Pro 07A připravit volby celých kategorií, souhlasy a závislosti, umístění a rozhodování o neúplnosti, pinech a přečerpání. Pro 07B napojit obnovu před startem úloh, sledování a rušení přes TaskService, rozlišené výsledky a řešení osiřelých důkazů. Nutno určit trvalý způsob kvalifikace domén bez živé obnovy. Pro automatický Synapse před zapojením doložit souhlas nad přesným snapshotem. Do 08 blokovat širší prostředí, veřejnou retenci a skutečné externí přenosy. Zbývá finální fyzické ověření velkých transakcí i velkého původního stavu po zpřísnění kontrol.

**Veřejná aktivace NO-GO.** Práce končí u 06. Žádné zahájení 07, merge, vydání nebo publikace do artifacts/current.
