# Backup V2 – 08-FINAL: praktická kvalifikace a akceptace

Pracovní větev `feature/backup-v2`, výchozí HEAD 8414f2b, `main` 30c7c6e. Navazuje na [07B-CLOSE](BACKUP_FORMAT_V2_07B_CLOSE.md) a brány 08A/08B v [07B-FINAL](BACKUP_FORMAT_V2_07B_FINAL.md). Veřejný Shell dál používá V1.

## Schválené zadání

Zadání SPB-V2-08-FINAL vložil uživatel 13. 12. 2026. Spojuje původní 08A a 08B do jednoho pracovního balíku. Cílem je kandidát připravený k vydání a jednoznačný verdikt GO/NO-GO, ne nová implementační roadmapa. Rozsah je zmrazený podle AGENTS.md. Nezbytné opravy v rozsahu se dělají rovnou. Ruby staticky a nezávisle potvrdila 8d8fdee..b8036dd bez závažného blokátoru; dynamicky to neověřovala.

1. **08A – praktická kvalifikace:**
   - nový privátní syntetický profil s chráněným ACL v `artifacts/spb-v2-08-final/`;
   - inventura svazků, médií a SMB/UNC, kde každý zápis mimo pracovní kořen vyžaduje výslovně schválený cíl;
   - matice: místní NTFS na stejném i jiném svazku, přenosné médium, SMB/UNC, ZIP64 10 GiB a velká kolekce s obnovou a kontrolou obsahu, se stanovenými velikostmi;
   - měřit čas, paměť, I/O, pracovní prostor a důkazy, s rozpočtem po svazcích plus 2 GiB;
   - R13-F05 (síťové zámky, ztráta spojení, dlouhé I/O, rušení, zotavení);
   - fyzické DPI, monitory, přístupnost, české texty a Light;
   - nedostupné vybavení je NOT RUN, nikdy PASS.
2. **08B – uzavření a akceptace:**
   - brány P-01 až P-07 a GAP-01 až GAP-08, bez zakládání nových;
   - D03 a Q08 cíleně ověřit a navrhnout jejich přijetí, test nepřepisovat;
   - opravy P0/P1, P2 jen při ohrožení dat, bezpečnosti nebo akceptace;
   - úplná předvydávací regrese;
   - kandidát Release win-x64 s locked restore podle FIN-8a, s auditem hranic a publikovanou V1, bez `artifacts/current`.
3. **Jedno předání:**
   - tento dokument, ROADMAP;
   - commit a push logických bloků po cíleném ověření;
   - rozlišit autorské a nezávislé důkazy;
   - závěrečný report s verdiktem a návrhem verzí.

**Hranice:**
- žádný merge/PR, `main`, force push, vydání, změna verzí nebo changelogů;
- žádná veřejná aktivace V2, živá migrace, retence ani GC;
- žádný zásah do `artifacts/current`;
- žádné násilné odemykání ani plošný úklid;
- vydání a akceptační výjimky rozhoduje uživatel.

### Schválené prostředí (13. 12. 2026)

| Položka | Rozhodnutí uživatele | Stav |
|---|---|---|
| Jiný svazek | jediný cíl mimo pracovní kořen: nová prázdná `E:\RadimHub-08-test` (NTFS, pevný, jiný fyzický disk). Chráněné ACL, jen syntetická data, výsledky zůstávají jako důkaz | schváleno |
| Fyzické DPI 125–200 % | uživatel měřítko neměnil | NOT RUN, Light ověřit na 100 % |
| Přenosné médium, NAS/SMB | vybavení není připojeno | NOT RUN, ověřit jen odmítnutí: loopback UNC do pracovního kořene a seam typu svazku |
| Více monitorů, výpadek napájení | jen jeden monitor, žádný bezpečný testovací stroj | NOT RUN |

Inventura:
- pevné NTFS svazky C (systém, 19 GB volno, nepoužit), D (pracovní kořen), E (schválený cíl) a F (nepoužit);
- žádné přenosné médium ani síťové mapování;
- jeden monitor 2560×1440 na 96 DPI;
- dotaz na 8.3 přes `fsutil` vyžaduje správce.

### Redukce rozsahu uživatelem (13. 12. 2026)

1. **Kolem 9:05** uživatel neschválil další několikahodinové velkoobjemové testy.
   - Běžící transakce se měla dokončit.
   - Zbylé kolekce měly mít 64–128 MiB a na E se měly ověřit jen scénáře jiného svazku.
   - Výkonnostní testy dalších velkých kolekcí šly do backlogu.
2. **Kolem 9:08** uživatel ukončil veškeré další testování včetně úplné regrese. Má se vyhodnotit dostupné, připravit kandidát a vydat verdikt.

Provedená opatření:
- Běžící transakce 4160 MiB doběhla (PASS).
- Kolekci 4160 MiB jsem zastavil 2 s po startu, ještě při generování syntetického zdroje.
- Kolekce 128 MiB na D doběhla.
- Kolekci 128 MiB na E jsem zastavil hned po startu, ještě před transakcí.
- Zbytky obou ukončených běhů jsem jako syntetická regenerovatelná data odstranil.
- Skupiny external, backup, restore, domain, lab a probe se v 08 nespustily.

## Výsledky

Testovací kód revize 29daf6b. Produkční zdroje, zámky a konfigurace sestavení jsou shodné s b8036dd: `git diff b8036dd HEAD -- src` je prázdný. Commity 3b2b859, d9bf597 a 29daf6b mění jen testy a dokumentaci.

Vše jsou **autorské** běhy Claude v `artifacts/spb-v2-08-final`:
- runner `run-08.ps1`, SHA-256 1CEAFD2E…C2A9;
- `publish.ps1`, SHA-256 C668352C…8CE3;
- soupis `logs.sha256`, SHA-256 60565E971D1127E11811C551F3408BA1244608DC2734CF575F2E2253A7D1453E.

Nezávislé je jen statické potvrzení Ruby nad 8d8fdee..b8036dd.

### 08A – praktická matice

| Kombinace | Svazek / spojení | Výsledek |
|---|---|---|
| ZIP64 skutečný 10 GiB, zápis + ověření | D, NTFS pevný HDD | **PASS**, 182 s celkem, ověření 87,6 s (117 MiB/s), přírůstek RSS 15 MB |
| 10 000 položek | D | **PASS**, ověření 1,0 s, přírůstek RSS 49 MB |
| Transakce 4160 MiB, Replace, rollback + commit, kontrola revizí | D | **PASS**, 1487 s, špička na disku 17,4 GB, přírůstek RSS 22,7 MB, recovery Clean |
| Kolekce 128 MiB, Replace + Merge, kontrola obsahu všech členů | D | **PASS**, Replace 9,8 s / RSS 64 MB / disk 671 MB / přečteno 5,1 GB; Merge 13,4 s / 70 MB / 805 MB / 6,6 GB |
| Kolekce 2 a 32 MiB (cílené ověření harnessu) | D | **PASS** |
| Kopie V2 (mirror) D→E: copy, confirm, retry, limit, kolize, replace, cancel, jiný cíl, oba restarty | D→E | **PASS** (cíleně i v řadě, 30 s) |
| Odmítnutí UNC (loopback do pracovního kořene), přenosného, síťového a neznámého svazku | UNC, seam | **PASS**: lokální publikace ověřena, na cíli nic |
| Q08 cizí handle ve stagingu obnovy | D | **PASS**: IOException 0x80070005, data beze změny, bez pending a zbytku, recovery Clean, opakování uživatelem Committed |
| Kolekce 128 MiB a ZIP64/transakce na E | E | **NOT RUN**, redukce uživatelem; na E ověřena jen kopie V2 |
| Kolekce 4160 MiB (GAP-02 v plné velikosti) | D/E | **NOT RUN**, backlog |
| V1 externí publikace na UNC a na E, nedostupný cíl | – | **NOT RUN** v 08 |
| NAS/SMB vzdálený, ztráta spojení před/po potvrzení, odpojení média, výpadek napájení | – | **NOT RUN**, chybí vybavení. V2 tyto cíle z návrhu odmítá (doloženo výše) |
| Fyzické DPI 125–200 %, více monitorů, čtečka obrazovky | – | **NOT RUN**, rozhodnutí uživatele / jeden monitor |
| Light stavy z CLOSE | – | **NOT RUN**: snímky jsou připravené v testu d9bf597, laboratoř se nespustila |

### 08B – brány pro vydávanou konfiguraci

Vydávaná konfigurace je veřejná V1. V2 je v ní jen interní a nedosažitelná: Program, ShellComposition, nastavení i timer jsou beze změny a `CheckManagedAsync` nemá volajícího, což ověřil audit IL v CLOSE.

| Brána | Doklad | Vydání s neaktivní V2 | Veřejná aktivace V2 |
|---|---|---|---|
| P-01, GAP-01/05/07 | Mutace a skutečný ZIP64 10 GiB (GAP-05) PASS na runtime 10.0.16. GAP-07: `dotnet nuget verify` SharpZipLib 1.4.2 s podpisem NuGet.org, contentHash = zámek, MIT a commit v nuspec. D03/D05 z CLOSE | splněno autorsky | chybí nezávislé review parseru |
| P-02/05, GAP-02/03/08 | D a E pevné NTFS, kopie na jiný svazek, odmítnutí UNC/přenosných, transakce 4160 MiB, kolekce 128 MiB | netýká se (V2 neaktivní) | podporované prostředí jen pevné lokální NTFS. NAS, média a napájení NOT RUN. GAP-08 (stejný účet) přijatá mez |
| P-03, GAP-04 | Restarty, žurnál, recovery a runbook v regresi CLOSE; Q08 | splněno autorsky | nezávislé posouzení závodů a upgradu s pending chybí |
| P-04/06 | CAL-R07/R09 a interní politika | netýká se | chybí opt-in, veřejné předvolby, schválený přechod V1 a samotná veřejná cesta |
| P-07, GAP-06 | Compat (pět adaptérů, Prism 1–3, Calendar 1–2), domény a V1 v CLOSE na shodných zdrojích | splněno, převzato | totéž |
| D03 | Vadný vstup odmítnou obě cesty, liší se jen kategorie (Structure / UnknownFormat). Kód readeru a směrování beze změny od cebeb94 | **navrženo přijmout**, test zůstává FAIL | totéž |
| Q08 | Doložené chování fail-closed a opakování uživatelem, bez rizika dat | **navrženo přijmout** jako riziko dostupnosti; úzká oprava `Directory.Move` vlastního stagingu je možná později | totéž |

### Regrese a kandidát

- **Úplná regrese v 08: NOT RUN** (ukončeno uživatelem). K dispozici je autorská regrese CLOSE nad b8036dd se shodnými produkčními zdroji, převzatá podle AGENTS.md:
  - Backup 32/32 a Restore 50/50;
  - Compat, Calendar 15/15, V1 22/22, 15/15, 7/7, Synapse, Pathfinder a Prism;
  - 25 scénářů laboratoře a audit hranic (15 dvojic, 14 odmítnutí);
  - sondy Q a R13 (D03 FAIL);
  - publikovaná V1 7/7.
- Nové testy 08 (Q08, kontrola obsahu kolekce) prošly cíleně. Moduly mimo dotčené domény (XmlFeeds, ImageProcessing, FileNaming a jejich celé sady) se v 07B ani 08 nespouštěly.
- **Kandidát 08** `artifacts/spb-v2-08-final/candidate`:
  - revize d9bf597, čistý strom, Release win-x64 framework-dependent, locked restore;
  - 253 souborů, 121 313 065 B, bez test hostu a fixtures, zámky beze změny;
  - manifest 77E66DDC…825F, EXE D874EE92…8ED3, DLL 1C40AC61…37D3;
  - proti kvalifikovanému kandidátovi CLOSE (b8036dd) stejné soubory. Liší se jen 40 vlastních sestavení a PDB zapsanou revizí (`0.6.1+d9bf597…` vs `0.6.1+b8036dd…`); cizí soubory jsou bajtově shodné;
  - audit-candidate a publikovaná V1 nad tímto kandidátem: **NOT RUN**.

### Backlog

- Velké kolekce 4160 MiB na D/E a celá praktická sada na E (benchmark).
- V1 externí publikace na E a UNC v 08.
- Light snímky stavů CLOSE.
- Q08 úzká oprava.
- Automatický timeout managed operací.
- Body backlogu z CLOSE.

## Stav předání

**Verdikt (autorský): podmíněné GO pro vydání konfigurace s veřejnou V1 a neaktivní interní V2. Veřejná aktivace V2 je NO-GO.**

Nezbytné k vydání:
1. Výslovné přijetí odchylek D03 a Q08 uživatelem.
2. Úplná předvydávací regrese podle AGENTS.md nad vydávanou revizí, včetně audit-candidate a publikované V1 nad vydávaným kandidátem. Jinak výslovná výjimka uživatele, která přebírá regresi CLOSE nad shodnými zdroji. Jen tento bod je skutečný blokátor podle pravidla repozitáře: větev mění Backup, Restore, Shell a moduly proti `main` (105 commitů) a moduly mimo dotčené domény nebyly v 07B ani 08 spuštěny. Odhad z CLOSE je asi 35 minut plus sady ostatních modulů.
3. Rozhodnutí o verzích a sloučení.

Návrh verzí (zatím se nemění):

| Komponenta | Změna |
|---|---|
| Backup | 1.2.0 → 1.3.0 |
| Restore | 1.0.1 → 1.1.0 |
| Shell | 0.6.1 → 0.7.0 |
| Prism (ImageConverter.Module) | 0.7.0 → 0.8.0 |
| Rozcestník | 1.15.0 → 1.16.0 |
| Calendar | 0.5.0 → 0.6.0 (nový veřejný predikát) |
| Integration | 1.1.0 → 1.2.0 |

Ostatní komponenty jsou bez změny.

Zbývající krok RELEASE:
1. rozhodnutí uživatele k bodům 1–3;
2. po souhlasu regrese, nebo zápis výjimky;
3. změna verzí a changelogů;
4. merge do `main` a sestavení vydání (`artifacts/current` jen na pokyn).

Veřejná V2 vyžaduje samostatnou implementaci aktivace a uzavření P-01, P-03, P-04/06 a P-05 a není součástí tohoto vydání.

**Prostředí:**
- Na E zůstává `E:\RadimHub-08-test` se syntetickými důkazy (asi 15 kB).
- Kandidát, `build/bin`, logy a snímky jsou v `artifacts/spb-v2-08-final`.
- Odstraněny byly jen mezivýstupy `rid`, `build/obj` a zbytky dvou ukončených běhů.
- Git artefakty nepřenáší, na jiném počítači je nutné nové sestavení.
