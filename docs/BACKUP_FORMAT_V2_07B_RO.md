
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
