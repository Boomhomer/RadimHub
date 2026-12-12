
# SPB-V2-07B-RO • diagnostika v laboratoři

Schváleno 12. 12. 2026 od dee51f3c37943342b4cdcf4a9accc466ad73b0ed na feature/backup-v2, čistý strom a shodný origin. Main 9cb6c0d. Zadání SHA-256 21A8BA254723D5B3B8ADC2EA04AB047FCE725D9DA081237392C5B7903B3BD1DE. Lokální report G07 má shodný otisk s dokumentem 07A (3F636567694011580EE989DA16BE7A3BCBC3E05FDF49B9F9128927712D90C148).

Rozsah RO-1 až RO-6 je ověření izolace, čtení recovery, evidence a prostoru, stav úloh a návrh lifecycle, skutečná vizuální a integrační kontrola a předání. Poté pouze při splnění bran interní BFX-1 až 7 se samostatnou dokumentací. Zakázány operace s živými daty, připojení zápisů či rozhodování, externí provoz, 08, vydání, změny verzí a current.

## Inventura RO-1

- LabProfile vlastní kořeny NTFS, lease a identity. Check pro běžnou práci vyžaduje průchod recovery. Čtecí cesta opakuje fyzické kontroly i při blokaci, bez povolení k zápisu. LabWindow řídí stav SettingsWork na privátní TaskService. ManualPage, DraftPage a RestorePage používají LabPage, zůstávají omezené pravidly 07A. BackupLab a VisualMatrix jsou pouze v testovacím exe.
- RestoreCoordinator.Diagnose() vrací RecoveryReport s Advice, důvodem a RecoveryStepReport včetně ProofStatus, uložené a pozorované fáze. Neověřený marker i konflikt jsou nejistota. RecoveryArtifacts.Inspect(gate) samostatně klasifikuje přímé položky. Cleanup ani ExportDiagnostic se nevolají, umístění všech cílů není doloženo.
- Každá sonda bere samostatně RestoreGate.EnterExclusive s omezeným čekáním. OpenOrCreate může založit restore.lock. Vlastní startup 07A jej zakládá před diagnostikou, čtení požaduje jeho existenci. Výjimky oprávnění, I/O, konfliktu zámku i neplatného formátu znamenají nedostupnost. Žádné automatické zotavení. Každé čtení má vlastní čas, není společnou transakcí.
- InspectManaged a DescribeManaged čtou LoadIndex bez LockIndex, kontrolují migrační důkaz, identitu a digest. ManagedFootprint zahrnuje velikosti záznamů a nejasné capture, bokem vybrané sidecary. Aktivní capture a celý fyzický strom v Room doloženy nejsou. V UI žádné rozhodování podle zůstatku.

## Stav předání

### RO-1

Release locked restore, initial.log 0 chyb a varování, --backup-v2-lab read PASS v read.log. Kontrola ACL, atributů, jmen, identit, času zápisu a SHA souborů kolem obou čtení včetně režimu Blocked. Alias, cizí adresář, hardlink a zaniklá relace odmítnuty. Audit LabRead.cs bez zakázaných volání. Za chybějící lock vrací sonda nedostupnost, stávající lock se za účelem testu neodstraňuje. Další krok RO-2.

### RO-2 po 3b05182

DiagnosticsPage čte na pozadí pouze na požádání a po uvolnění náhledu. Při blokaci zůstává jedinou přístupnou kartou, bez exportu a retry. Přepnutí či zavření během čtení je odmítnuto. Důkaz o jednotlivých krocích zůstává oddělený od fáze celé operace.

ro2-recovery.log PASS. Skutečné Clean, terminální V2 archiv, ověřený marker nad Committed, zamčený a cizí ukazatel, chybějící a poškozený žurnál. Dvojí čtení a shoda metadat. První kontrola po vytvoření pending odhalila zastaralý LastWriteTime adresáře recovery z enumerace. Před porovnáním obou snímků se nyní načítají aktuální metadata přes Refresh, porovnání zůstalo úplné. ro2-visual.log prošel včetně přechodu po Apply, kontroly otisku a prohlídky snímku terminal (96 DPI, Dark). Další krok RO-3.

### RO-3 po 45d5630

SampleEvidence.Seed před otevřením okna vytvoří v privátním samples malé testovací dokumenty přes AutomaticEvidence.Pack a Encode včetně skutečných identit kořene a dokumentu. Údaje o archivech a přenosech jsou smyšlené, UI je označuje jako ukázku. Žádné vytvoření archivů, migrace, plánování ani přenos. Skutečné čtení přes InspectManaged a DescribeManaged. P-06 beze změny.

ro3-space.log PASS. Chybějící, cizí, chybná verze a digest odmítnuty bez změn, 5 120 B záznamů a 34 359 733 248 B rezervací, místní pin, historické pořadí, otevřené pořízení, chráněné odstranění, externí rozhodnutí, nepřiřazený staging a formát long.MaxValue. ro3-visual.log PASS, prohlédnut samples, Dark 96 DPI. Další krok RO-4.

### RO-4 po 90419e9

Program → ShellComposition.Start → RecoveryLifecycle a RecoveryStartup.Start → CanOpenEditors → CreateShell, editory a následně plánovač. Toto pořadí V1 zůstává. Budoucí návrh po restartu nejprve ověří recovery. Blocked i Deferred ponechají editory a zápisy uzavřené. Pouze oprávněná standardní recovery může změnit stav. Teprve průchozí výsledek dovolí editory a následně plánovač. Čtení nikdy neotevírá bránu.

TaskService.Snapshot a GetDetail ukazují posledních 12 úloh vlastní relace. SettingsWork.Run čeká na terminální výsledek, Cancel je žádost. Detail exportu a Apply pochází z prezentačního adaptéru 07A, bez opisování výjimek. Diagnostika nevytváří další úlohy v evidenci. Při odchodu výsledky zaniknou.

ro4-diagnostics.log a ro4-visual.log PASS. Dvojí čtení, pokus zavřít při práci, rušení syntetické úlohy přes skutečné SettingsWork, ověření dokončení, návrh a motiv zachovány, blokace přežila navigaci a refresh. Prohlédnuty reading, cancelled, blocked-ro a samples s reálnou historií exportu, konfliktu a neúplného commitu. Během čtení tmavý motiv nadměrně tlumí celou kartu, v RO-5 omezit deaktivaci na akci.

### RO-5 po 465a2e0 • reprodukce

Windows x64, SDK 10.0.405, z kořene repozitáře. Na jiném hostu je nutný nový build. Postup založení privátního lokálního NTFS adresáře včetně ACL viz [07A](BACKUP_FORMAT_V2_07A.md), použijte místo spb-v2-07a výhradně spb-v2-07b-ro. Výstupy v artifacts/spb-v2-07b-ro se nepřenášejí přes Git.

```powershell
$r = "$pwd\artifacts\spb-v2-07b-ro"
$env:TEMP = $env:TMP = $env:RADIMHUB_SETTINGS_INTEGRATION_TEST_ROOT = "$r\tmp"
dotnet build tests/RadimHub.Tests -c Release --artifacts-path "$r/build" --disable-build-servers -p:RestoreLockedMode=true
dotnet build src/RadimHub.Shell -c Release --artifacts-path "$r/build" --disable-build-servers -p:RestoreLockedMode=true
$bin = "$r\build\bin\RadimHub.Tests\release\RadimHub.Tests.dll"
dotnet $bin --backup-v2-lab ui
```

Každý běh otevře vlastní lab-&lt;GUID&gt;. Pouze tlačítko Obnovit přehled zahájí čtení. Během sondy se deaktivuje jen tato akce. Formulář odmítne přepnutí nebo zavření do návratu a obnoví fokus. Žádné sondování časovačem. Průchod klávesnicí je testovaný přes WinForms fokus a SelectNextControl. Ověření obsahu a důkazů probíhá výhradně v nových privátních adresářích. Současný zásah cizího procesu se stejnými právy do nich není kvalifikovaným scénářem.

Audit diffu proti dee51f3 v src prázdný. Čtení probíhá jen z LabWindow přes DiagnosticsPage → Reader a Jobs. Kontrola LabRead, LabJobs, SpaceView, SampleEvidence a DiagnosticsPage bez volání obnovy, výmazu, rozhodnutí, kvalifikace či automatických zápisů. Změny veřejné navigace, V1, startupu, timeru a plánovače žádné. Proto je rozsah regrese omezen na laboratoř, Settings a reprezentativní V1 kompozici. Integrační testy původního produktu běží odděleně na vlastních fixture. D03 a přechodná chyba V1 rename zůstávají mimo opravy RO. Historické 133/133 z G07 se nezapočítává.

Finální vizuální sada má 77 ověřených PNG v visual, seznam visual/manifest.csv s SHA-256 A324DDDC7C52D28D4E66AC148DD19F7143C7D7D8EE4A339CEFAF26F279AE35DC. Sloupec source rozlišuje čtení, ukázku a laboratoř. Reprezentativní prohlídka zahrnula oba motivy, minimum 690 × 540 i běžné okno, prázdný přehled, stav během čtení, zrušení a návrat, clean, skutečný pending bez žurnálu, ukázkovou blokaci a odklad, nejasné rezervace a externí rozhodnutí, zalomení, posuv i návrat fokusu. Při posuvu se část textu nachází mimo výřez, zůstává dosažitelná. Skutečné DPI 96, 125/150/200 % syntetické škálování formuláře a písma. Fyzické více monitorů, skutečná vyšší DPI, čtečka obrazovky a vysoký kontrast neověřeny.

Release Shell a RadimHub.Tests 0 chyb, 0 varování. Parametr ui nahrazen scénáři boundary, manual, draft, preview, apply, visual, matrix, read, recovery, space a diagnostics, 11/11 běhů exit 0. --settings-integration 15/15, --settings-shell 7/7. Příkazy a výsledky v runs.txt, ro5-*.log, integration.log a shell.log. Výsledky jsou nově měřené na pracovním kódu tohoto checkpointu.

V1 v1.log 3/3 přes testovací exe --settings-composition --only 'a manual backup of all five|the background check creates|a committed restore through'. Původní UI ve vlastních integračních fixture ověřilo zálohu pěti adaptérů se souhlasem, kontrolu po startu i potvrzenou obnovu. Žádné selhání V1 rename. Následuje předání RO-6.

### RO-6 • uzavření

**GO pouze pro čtení v izolované laboratoři.** Testovaný kód c583f61fad2f0de275046f39c1dfae8197d05559, ověřen proti originu s čistým stromem. Dokumentační checkpoint identifikuje `git log -1 --format=%H --grep="07B RO-6:"`, přesné SHA přebírá úvod následujícího dokumentu BFX. Pouze testy a dokumentace, bez vydání a změny verzí. Pracovní náhled po ověření vlastníka a umístění odstraněn. Zůstávají snímky, sestavení, logy a důkazy v lokálním ignorovaném prostoru.

Nezávislé review se zde neprovádělo. Celá 07B, rozhodovací UI, managed zápisy z UI, produkční kvalifikace, veřejná V2, 08A, 08B, merge a release jsou NO-GO. Otevřené G07-F01/F02/F03, Q04-F03, Q05-F01, OBS01/02/03 a umístění Pathfinder/Prism přecházejí do schválených interních BFX. Další brány z registru 07A v ROADMAP platí včetně V1 rename, D03, R13-F05, externího NeedsDecision, trvalé coverage a GC sidecarů. Po BFX cílené nezávislé review a samostatná autorizace připojení.
