# Backup V2 – 07B-CLOSE

Pracovní větev `feature/backup-v2`. Navazuje na [07B-FINAL](BACKUP_FORMAT_V2_07B_FINAL.md). Veřejný Shell dál používá V1.

## Schválené zadání

Zdroj je zadání SPB-V2-07B-CLOSE pro Claude (SHA-256 9dd61812e4041135f2e1983b40f21bbd2b9557a5c525cc6c9c38b0c683e1c9f4). Nahrazuje nedokončené zadání REVIEW. Výchozí revize je fd390e5440a3354a144591b6695ad1a4a65538a8, rozsah review cebeb94..fd390e5. Produktový rozsah je zmrazený: žádné nové funkce, obecné refaktory, protokoly ani kvalifikační etapy. Platí D-FIN-01 až 06, P-06 a CAL-R07/R09.

1. **Review a opravy.** Cílené review se zaměřením na ztrátu dat, nekonzistenci, neoprávněný zápis nebo mazání, falešně hlášený úspěch a nefunkční schválené scénáře. P0/P1 opravit povinně, P2 jen při ohrožení dat, bezpečnosti nebo schválené funkce, ostatní do backlogu se zdůvodněním. D03 a Q08 rozlišit na diagnostickou odchylku a provozní riziko. Test nepřepisovat na PASS, žádné plošné retry. Kontroly vlastního kódu označit jako autorské. Nezávislé potvrzení patří jinému agentovi nejpozději před 08A, pokud je jejím předpokladem.
2. **FIN-6 Prism.** V interní syntetické kompozici nad existujícím žurnálem: společná registrace čtyř cílů (bloby, manifest, profily, pracovní plocha), tatáž registrace pro zotavení před otevřením editorů a společné zmrazení všech vlastníků po celou operaci. Ověřit izolaci neúplné knihovny, stale plán, konflikt editoru, shodný blob, rollback, restart a uvolnění zámků. Replace v3 v rozsahu, starší vstupy a Merge zůstávají v kompatibilní cestě jen pro náhled. Apply v interním UI pouze s doloženým kontraktem. Bez automatického úklidu zotavení, nové trvalé autority retence Prismu a změny formátu archivu.
3. **FIN-7 Správa.** V existujícím interním WinForms ověřit skutečný budget hold, neprázdnou migraci syntetických V1 fixtures, zrušení a timeout při dlouhém I/O a opětovné otevření rozhodnutí. Nejistá operace není úspěch, Busy/stale/zrušení zachovávají ochranu, retence vyžaduje platný důkaz, nic se nemaže bez schválení. Bez produkčního plánovače a automatické aktivace, trvalé důkazy jen v Shellu, bez GC sidecarů.
4. **Kvalifikace a uzavření.** Rozsah testů podle AGENTS.md a skutečných změn: reprodukce závažných nálezů a nové scénáře, regrese dotčených domén, Backup/Restore a veřejné V1, audit integračních hranic, zamčený Release publish win-x64 do samostatného kandidáta. Vizuálně jen nové nebo změněné stavy UI. Existující harness, žádná paralelní infrastruktura. Výsledky PASS/FAIL/NOT RUN s rozsahem a revizí. Chybějící historický artefakt není PASS. 07B lze uzavřít, pokud FIN-6/7 splní interní rozsah, nezůstane vážný blokátor a veřejná V1 funguje. GO pro 08A je doporučení, nikoli oprávnění ji spustit.

**Bezpečnostní meze.** Jen `feature/backup-v2`: žádný main, merge/PR, force push, vydání, změna verzí a changelogů, veřejná aktivace V2 ani zásah do `artifacts/current`. 08A/08B se nezahajuje. Žádný živý profil, NAS/SMB/UNC, živá migrace, retence nebo GC, odpojování médií ani výpadek napájení. Nový ověřený privátní syntetický kořen s chráněným ACL, oddělené TEMP/TMP, plný rozpočet plus 2 GiB rezerva. Při nejistotě zastavit zápis a zachovat důkazy. Žádné násilné odemykání ani plošný úklid, žádné další klony, worktree ani subagenti. Logické bloky commitovat a pushovat na pracovní větev. Pevná cesta: 07B-CLOSE → 08A → 08B → RELEASE.

## Výsledek

### Revize a autorství

Výchozí 8d8fdee: fd390e5 a pravidla rozsahu v AGENTS.md, převzato fast-forwardem se souhlasem uživatele. Commity etapy:

| Commit | Obsah |
|---|---|
| 39663a9 | CLOSE-0, zadání |
| 14d053d | CLOSE-1, FIN-7 |
| b8036dd | CLOSE-2, FIN-6 |

Testovaná revize je b8036dd38946496cae843de0280d55e4d5de8fd1 s čistým stromem. Tento dokument následuje v dalším commitu.

Veškeré review a testy jsou **autorské**: Claude psal FIN-1, část FIN-2 i všechny opravy CLOSE. Formát archivu, veřejná V1 cesta, verze ani changelogy se nezměnily.

### Review a nálezy

V rozsahu cebeb94..fd390e5 cílené review nenašlo doložený P0/P1 nález. Prošlo rozhodnutí, evidenci, kopii, kvalifikaci, důkaz obnovitelnosti, retenci, inventář, kompozici a projekci Prismu.

Opravy v CLOSE:
- dva blokátory FINAL (FIN-6/7);
- drobné nálezy z běhů, které spadají do rozsahu FIN-7 a obnovy v okně:
  - zadržení enginu kvůli místu teď uvádí důvod;
  - zadržení rozpočtu v okně má vlastní zprávu;
  - odmítnutí editorů se zobrazí přesným textem, ne obecnou chybou.

| Položka | Klasifikace | Podmínka přijetí | Vlastník a termín |
|---|---|---|---|
| D03 (OBS-R13-06) | **Pouze diagnostická odchylka.** gap-before-first-member odmítne reader (Structure) i směrování (UnknownFormat). Nic se nečte do cíle ani nezapisuje. Reader, směrování ani formát se od cebeb94 nezměnily. | Test zůstává FAIL (exit 1, 1 neočekávaný případ) a nepřepisuje se. Odmítnutí musí zůstat v obou cestách. Uživatel vidí jinou chybovou hlášku. | Backup + Storage, rozhodnout o sjednocení kategorie před 08B |
| Q08 V1 rename | **Provozní riziko dostupnosti, ne integrity.** Directory.Move při cizím otevřeném handle vrací IOException 0x80070005, které TransientFileSystem nepovažuje za přechodné. Retry se tedy nespustí. U staging→pending (RestoreCoordinator) operace selže před změnou aktivních dat a staging se odstraní, nebo zůstane k revizi. Po commitu přesun archivu zůstává pod evidencí zotavení. Bez ztráty dat a bez falešného úspěchu. Plošný retry se podle zadání nezavádí. | Selhání se hlásí jako neúspěch a uživatel může operaci zopakovat. Ověřeno jen sondou Q a rozborem kódu. Krátkodobý cizí filtr (skener) nad stagingem dynamicky ověřen nebyl. | Storage + Restore, úzká klasifikace jen pro tento přesun nebo přijetí rizika před 08B |

**Backlog** (P2/P3, neohrožují data ani schválenou funkci):

| Nález | Zdůvodnění |
|---|---|
| PhysicalInventory.Measured počítá hardlinky dvakrát | jen zobrazení, rozhoduje Capacity |
| Cyklus ověřuje FitsCapture pro každý plán zvlášť proti stejnému inventáři | engine před každou capture znovu kontroluje Capacity a rezervu 2 GiB |
| RecordQualificationAsync věří výsledku volajícího | řídí to allowlist volajících v IL auditu, IVT není hranice |
| Acknowledge vyžaduje dostupný ověřený zdroj i cílovou složku | konzervativní, nic se nemaže |
| VerifyPrism při rollbacku zablokuje start při nekonzistenci nebo nedostatku místa | fail-closed, řeší runbook R09 |
| Spravované operace v okně nemají automatický timeout | zavěšení drží Busy a ochranu; dlouhé I/O pod zámkem patří k R13-F05 v 08A |
| Rezervované místo mezi poznámkou plánu a potvrzením v okně obnovy | jen rozvržení |

### FIN-6 Prism – hotovo v interním rozsahu

`V2Context` přidá do svého jediného planneru čtyři účastníky sady Prism (`ImageConverterTransfer.RestoreSet`, `RestorePlanner.AddPrismSet`). Děje se tak před startovním zotavením, tedy před stránkami a editory. Žurnál i zotavení je najdou přes `Resolve` podle identity úložiště.

**Kdy se obnovuje přes sadu:**
- Plánuje se přes ni jen samostatný výběr Prismu, Replace, payload v3 a zřízená knihovna (library.lock).
- Merge, smíšený výběr, starší payload a nezřízené úložiště zůstávají u stávajícího adaptéru jako náhled.

**Zámky a editory:**
- `Apply` drží exkluzivní gate a library.lock po celou operaci.
- Editory zmrazí před claimem a po commitu nebo blokaci je nechá zmrazené. Další obnova je odmítnuta.
- Kolekce blobů se drží jako adresář.

**Okno:** stránka Obnova nabízí Apply jen pro tento plán a popisuje čtyřdílnou sadu.

**Ověřeno (`prism-context`):**
- registrace;
- izolace neúplné knihovny (odmítnuta před stagingem, otisk beze změny);
- stale plán;
- editor, který nelze zmrazit;
- zapisovatel a knihovna během operace;
- shodný blob;
- rollback a commit;
- šest bodů přerušení obnovených dvakrát přes `V2Context.Resume` (RolledBack/Committed, potom Clean);
- uvolnění zámků;
- průchod oknem.

**Záporná kontrola:** registrace až po startu vede ke stavu Blocked a test správně selže. Kontrola nebyla commitována.

### FIN-7 Správa – hotovo v interním rozsahu

`managed-ui-close` ve skutečném okně prochází:
- neprázdnou migraci syntetické V1 evidence (záznam V1 zůstane chráněný);
- zadržení rozpočtu v okně;
- dvě zadržení enginu (bez místa na metadata nic nezapíše; jinak NeedsDecision s důvodem);
- přeplánování;
- zrušení během simulovaného dlouhého I/O (žádná capture, nejistý stav zůstane chráněný);
- profil držený jiným vlastníkem (jen Busy, revize beze změny);
- znovuotevření rozhodnutí po restartu kompozice (Retry, LocalOnly a Acknowledge, důkaz „none“, LocalOnly skončí jako settled).

Spravované operace v okně nemají vlastní časový limit. Dlouhé I/O ukončí uživatel zrušením přes `Work`, ověřeno výše. Zavěšená operace drží Busy i ochranu a nic nevydává za úspěch. Automatický timeout by byl nová funkce, proto je v backlogu. Retence bez platného důkazu se nenabízí. Nic se nemaže bez potvrzení. Produkční plánovač, automatická aktivace ani GC sidecarů se nezavádí.

### Kvalifikace nad b8036dd

Vše jsou nové autorské běhy v `artifacts/spb-v2-07b-close`:
- runner `run-close.ps1` je kopie run-fin8.ps1 rozšířená o dva scénáře, SHA-256 04F6277D…FDC5;
- přehledy jsou v `logs/<skupina>/summary.txt`;
- soupis `logs.sha256` má SHA-256 9E21F5D9CB28B731D183A4FBD2F873838200A53E86F9ED2B903C276BBF37294C.

| Rozsah | Výsledek |
|---|---|
| Locked Release, 5 testovacích projektů | PASS, 0 varování |
| Backup / Restore | 32/32, 50/50 |
| Compatibility, Calendar Transfer | PASS, 15/15 |
| V1 composition / integration / shell | 22/22, 15/15, 7/7 |
| Synapse restore / validation, Pathfinder SPB-07B, Prism SPB-07C.3, IC-D7 P2-01 | 10/10, 5/5, 14/14, 6/6, 3/3 |
| `--backup-v2-lab`: 25 scénářů včetně prism-context a managed-ui-close | všechny exit 0 |
| Boundary | 16 volání, 15 povolených dvojic, 14 odmítnutí grantu |
| Sonda Q | findings=0 broken=0, Q08 OBS beze změny |
| R13 main / D05 | controls failed 0 / 0 neočekávaných |
| R13 D03 | **FAIL, exit 1**, jediný případ gap-before-first-member (viz výše) |
| Kandidát win-x64 framework-dependent, locked | 253 souborů, bez test hostu, zámky beze změny |
| Hashe kandidáta | manifest 192A0C13…09AC, EXE 7E2CE62B…2BF7, DLL 2F1AA287…D069 |
| audit-candidate | 2045 metod, 81 interních typů (+1 ManagedSpaceException), 15 dvojic, 0 neočekávaných |
| Publikovaná V1 nad kandidátem | 7/7, kandidát po běhu beze změny |

**Vizuální kontrola, 100 %, Dark:**
- Prohlédnuté nové a změněné stavy: close-prism-merge, close-prism-replace (potvrzení a Apply), close-prism-committed, close-budget a close-engine-hold s důvodem.
- Stavy z dřívějšího běhu: close-busy a close-reopened.
- Ostatní stránky se neměnily.

**NOT RUN:**
- fyzické vyšší DPI a Light pro nové stavy;
- automatický timeout spravovaných operací (neexistuje, viz backlog);
- cizí filtr nad stagingem (Q08);
- síť, NAS a 08A obecně.

**Úklid:** odstraněny jen regenerovatelné mezivýstupy (`spb-v2-07b-review/build`, `rid`, `build/obj`). Kandidát, `build/bin`, logy, snímky a kořeny scénářů zůstávají. Git artefakty nepřenáší, na jiném počítači je potřeba nový privátní kořen a nové sestavení.

## Stav předání

**Verdikt (autorský):**
- FIN-6 a FIN-7 splňují interní rozsah.
- Veřejná V1 i publikovaný kandidát fungují.
- Nezůstává žádný vážný blokátor. **07B lze uzavřít.**
- Otevřené zůstávají D03 a Q08 s vlastníky výše a body backlogu.
- Veřejná V2, živý profil, síť, merge a vydání zůstávají NO-GO.

**Doporučení pro 08A: GO, podmíněné.** Nejde o oprávnění 08A spustit. Před 08A má jiný agent provést cílené nezávislé potvrzení diffu 8d8fdee..b8036dd:
- registrace sady Prism ve sdíleném `RestorePlanner` (`_prism`, `Resolve`, výběr v `PreviewV2Async`, revalidace);
- zmrazení editorů v `V2Context.Apply`;
- scénáře `prism-context` a `managed-ui-close`.

Plošné review se nepožaduje. 08A dál vyžaduje samostatný souhlas uživatele a vyhrazený testovací cíl.

**Verze:** beze změny. Žádné schválené vydání, jde o interní kód na pracovní větvi.
