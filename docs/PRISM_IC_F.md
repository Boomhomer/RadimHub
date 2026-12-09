# IC-F – Finální stabilizace a kvalifikace Prismu

Hlavní dokument závěrečné etapy modernizace Prismu (Image Converter) na větvi `feature/prism-modernization`.
Předchozí etapy: [PRISM_AUDIT](PRISM_AUDIT.md), [IC-B](PRISM_IC_B.md), [IC-C](PRISM_IC_C.md), [IC-D](PRISM_IC_D.md),
[IC-E](PRISM_IC_E.md).

## 1. Schválené zadání (9. 12. 2026)

Výchozí commit `f3238fb`. IC-A až IC-E dokončeny, review IC-E8 uzavřeno s výsledkem GO, zahájení IC-F schváleno.
RH-027 (experimentální detekce duplicit) zůstává v backlogu; žádné nové uživatelské funkce.

1. **Architektura a životní cyklus prostředků:** souhrnná paměť souběžných dávek s grafickými podklady; životní cyklus
   snapshotů podkladů v programovém `PrismConversionSession`; uvolňování dekódovaných obrázků, podkladů, streamů,
   dočasných souborů a nativních prostředků; dokončení, zrušení, výjimka a předčasné ukončení; souběh náhledů, konverzí
   a programových požadavků. Nejdřív měřit, bez preventivního rozsáhlého refaktoringu.
2. **Výkon:** velké zdroje, rozsáhlé pracovní seznamy, dlouhé dávky, souběžné konverze s grafikou, cílová velikost
   s více pokusy, opakované otevírání a zavírání Prismu, opakované změny náhledu a nastavení, obnova rozsáhlého
   seznamu. Měřit čas, odezvu UI, paměť a její vývoj; rozlišit spravovanou a nativní paměť, nezaměňovat GC a cache za
   únik; porovnat s dřívějšími měřeními.
3. **Bezpečnost a integrita dat:** ochrana originálů a publikovaných výsledků, bezpečná publikace a kolize, nejistá
   publikace, identita souborů a přesměrované cesty, revize pracovního seznamu, evidence stažených souborů se SHA-256,
   úklid spravovaného úložiště, záznam startu dávky a obnova po přerušení, koordinace se zálohou a obnovou, neměnný
   rozsah dávky; symbolické odkazy, junction, hardlinky a síťové cesty v rámci deklarované podpory. Neověřitelné
   zapsat jako konkrétní omezení.
4. **Testovací infrastruktura:** opravit test „C3 module navigation“ (`RadimHub.ImageBatch.Tests`, UI v MTA) se
   zachováním smyslu; přezkoumat environmentální selhání, nestabilní UI testy, závislost na fyzickém vstupu, interní
   testovací háčky a jednoznačnost PASS / FAIL / NOT VERIFIED. Testy neoslabovat.
5. **Závěrečná kompatibilita:** kompletní regrese relevantních komponent (ImageProcessing, ImageBatch, ImageDownloading,
   FileNaming a Synapse, Prism a jeho programové rozhraní, RadimHub.Controls, Shell a záložky, Storage, Settings,
   Profiles, Backup a Restore, ostatní moduly v Shellu) podle AGENTS.md a rizika.
6. **Uživatelská kvalifikace:** motivy, kompaktní a standardní rozložení, DPI 100–200 % v dostupném prostředí,
   klávesnice, záložky, integrované postupy IC-E, skutečné akce `ShellLocations` (jednotlivě VERIFIED / NOT VERIFIED).
7. **Příprava vydání:** porovnat framework-dependent a self-contained win-x64 (velikost, závislosti, přenositelnost,
   kompatibilita s dosavadní distribucí), doporučit bez změny strategie; návrh verzí dotčených komponent (SemVer,
   AGENTS.md), verze zatím neměnit.
8. **Dokumentace:** tento dokument; aktualizovat PRISM_AUDIT, PRISM_IC_E, IMAGE_PROCESSING_ARCHITECTURE,
   IMAGE_CONVERTER_USER_GUIDE, dokumentaci nastavení, profilů a záloh a ROADMAP; návrh CHANGELOG. Zohlednit ROADMAP 3.0
   v `main`, zachovat plánování Mastermindu, Backup V2, Singularity, Calendaru, Disk Exploreru a dalších modulů. RH-027
   v backlogu; neuzavírat požadavky realizované částečně nebo jen pro Prism.
9. **Předání:** jednoznačné vady opravit s testy; při zásadním problému, riziku ztráty dat nebo překročení rozsahu se
   zastavit. Finální Release win-x64 do `artifacts/current`, identita SHA-256, zachovat logy, měření a snímky, commit
   a push. Report: opravy, měření, regrese, neověřené scénáře a rizika, doporučené verze a distribuce, připravenost
   integrace do `main`, GO / NO-GO pro vydání. Bez review a schválení žádný merge, změna verzí ani vydání.

## 2. Výchozí stav a rozsah změn IC-F

- Výchozí commit `f3238fb` (IC-E8), `origin/main` `d39577b`, společný předek `34698ec`. `main` od rozvětvení nezměnil
  žádný zdrojový kód (`git diff 34698ec origin/main -- src` je prázdný); překrývá se jen dokumentace (ROADMAP 3.0).
- Komponenty změněné modernizací Prismu proti `main` (IC-B až IC-E, `git diff 34698ec..f3238fb -- src`): modul Prism
  (`ImageConverter.Module`), engine `RadimHub.ImageProcessing`, `RadimHub.FileNaming` (nové `FileNameTemplate`,
  `FileRenameRule`), `RadimHub.Profiles` (`ProfileFamily`, `ProfileStore`), `RadimHub.Backup` (`BackupFormat`,
  `BackupRegistry` – záloha v3 s podklady), `RadimHub.Controls` (nový `ShellLocations`) a projektový soubor
  `RadimHub.ImageDownloading` (`InternalsVisibleTo`). Shell, Core, Contracts, Storage, Integration, Restore a ostatní
  moduly beze změny.
- Změny IC-F: oprava enginu (kap. 6, F-01) s testovacím háčkem; testovací infrastruktura (C3 v STA, výsledek
  NOT VERIFIED v `RadimHub.ImageBatch.Tests`); nové měřicí a bezpečnostní sady `--prism-icf-measure`
  a `--prism-icf-security` v `RadimHub.Tests`; dokumentace. Žádná nová uživatelská funkce, verze beze změny.

## 3. Architektura a životní cyklus prostředků (měřeno)

Měřicí sada `RadimHub.Tests --prism-icf-measure` (`IcfMeasureTests`, Release, syntetická data v dočasných složkách).
Každé měření vypisuje řádek `MEASURE:` s JSON. Paměť se hlásí odděleně: spravovaná (halda GC a commit GC), privátní
bajty procesu, odhad nativní paměti (privátní − commit GC: Magick.NET, GDI+, CLR) a počty handle, GDI a USER objektů.
Úplná kolekce se vynucuje jen tam, kde je otázkou držení objektu. Logy `artifacts/icf/logs` (`measure-all.log` = celý
běh M1–M9; `M7.log`, `M8.log`, `M9.log` = finální běhy upravených měření).

| Otázka | Výsledek |
| --- | --- |
| Snímek podkladů v `PrismConversionSession` (M1) | Dva podklady 4000 × 4000 (32 Mpx) = 122,7 MiB spravované paměti. Snímek žije, dokud volající drží relaci (záměr: relace nese `Request` se snímkem), po jejím uvolnění zmizí. Bez držení relace ho po dokončení ani po zrušení nedrží engine, `ImageBatchTaskService` ani `TaskService` (slabé reference uvolněny, halda zpět na 0,7 MiB). |
| Výjimka a selhání (M8) | Relace s poškozenými zdroji a nezapisovatelným výstupem: všech 6 položek Failed, snímek uvolněn. Výsledek se zveřejní těsně před doběhnutím úlohy (pokračování běží asynchronně), proto snímek ještě 30–60 ms žije; pak se uvolní (opakováno 15×, vždy uvolněn do 60 ms). Není to únik. |
| Souběžné programové dávky s grafikou (M2) | 8 vstupů 2000 × 1500, dva podklady 32 Mpx: 1 dávka 15,3 s, špička privátních 302 MiB / spravovaných 127 MiB; 2 souběžné 26,3 s, 476 / 250 MiB; 4 souběžné 53,4 s, 724 / 494 MiB. Spravovaná paměť roste lineárně ~122 MiB na dávku (každá má vlastní snímek), nativní je omezená globální admission enginu (2 současné nativní operace). Po skončení se vše vrátí na výchozí hodnotu (zbytek je jen rezervovaný commit GC). Souhrnný strop snímků neexistuje. |
| Náhledy + programová konverze (M9) | Náhled výsledku 3000 × 2000 v pracovní ploše: samostatně medián 2,0 s; během programové dávky (40 × 3000 × 2000 → JPEG s grafikou 16 Mpx) medián 5,0 s, max. 5,4 s – sdílí admission 2. UI zůstává plynulé (nejhorší pauza pumpy zpráv 0 ms při čekání), špička 321 MiB; snímek dávky po jejím konci uvolněn (46 ms). |
| Dekódované obrázky, streamy, dočasné soubory | Dlouhá dávka (M4) bez růstu: privátní 32–39 MiB, spravovaná 4–8 MiB po čtvrtinách, handle po dávce zpět na 347. Během dávky drží engine ~2 handle na zdroj (záměrné „piny“ zdrojů proti záměně, C1); 1000 zdrojů ≈ 2 000 handle. Dočasné soubory: engine sady C2–C4 a D2 (regrese) beze zbytků. |
| Opakované otevírání a zavírání (M5) | 30 cyklů záložky s 200 položkami: GC halda 2,4 → 5,4 MiB, privátní 43 → 63 MiB, handle 607 → 655, GDI 88 → 99, USER 190 → 206 po prvních 10 cyklech a pak beze změny (cykly 10, 20, 30 shodné). Plató = jednorázové cache WinForms a GDI+, ne únik. |

Závěr: životní cyklus snímků, dekódovaných dat a nativních prostředků je v pořádku; žádný únik ani zbytečné držení
v produktovém kódu (dvě původní zjištění „držení“ byla lokální proměnná měřicího testu v Release JIT – měření
přepracováno do samostatných metod). Riziko k rozhodnutí (ne vada): souhrnná paměť souběžných programových dávek
nemá strop. Pracovní plocha spouští jen jednu dávku, produkční volající s více souběžnými dávkami zatím neexistuje;
při RH-041 (sledované složky) omezit souběh dávek s grafikou (fronta nebo sdílená mez paměti snímků). Preventivní
refaktoring IC-F neprovádí.

## 4. Výkon (měřeno, Release)

| Scénář | IC-F | Dřívější měření |
| --- | --- | --- |
| Velký zdroj 6000 × 4000 (24 Mpx) PNG → JPEG s grafikou (M3) | 0,93 s, nárůst privátních ~140 MiB | E1: náhled 24 Mpx jednotky sekund |
| 8000 × 4000 (32 Mpx, limit enginu) | 1,22 s, špička 187 MiB | – |
| Cílová velikost 900 kB, šumový 4200 × 2850 bez zmenšení | 2 pokusy, nesplněno (2,15 MB při q30), 1,6 s; uloženo s varováním | IC-D: ≤ 30 pokusů |
| Cílová velikost 300 kB se zmenšením | 4 pokusy, měřítko 0,5, 405 kB, nesplněno, 3,4 s | – |
| Dlouhá dávka 1000 × 800 × 600 PNG → WebP s grafikou (M4) | 39,2 s (25,5 obr./s), špička privátních 43 MiB, trend plochý | – |
| Opakované otevření záložky s 200 položkami (M5) | medián 1,75 s, max. 2,8 s (z toho synchronně `OpenModule` 1,6 s) | neměřeno |
| Opakované změny náhledu a nastavení, 30 × 3000 × 2000, 60 kroků (M6) | výsledek medián 2,0 s, max. 3,4 s; nejhorší pauza UI 222 ms; privátní 54 → 81 MiB s platem (nativní cache), GDI/USER stabilní | E1: 4 Mpx ~4–5 s |
| Import 5000 položek (M7) | 12,8 s, nejhorší pauza UI 135 ms | IC-B: 12,3 / 10,6 s |
| Uložení seznamu 5000 položek | soubor 2 148 KiB zapsán do 2,0 s (interval ukládání 2 s), načtení úložištěm 31–120 ms | – |
| Filtr nad 5000 položkami | max. 74–170 ms na úhoz | E7: 2000 položek 18–28 ms |
| Obnova 5000 položek po restartu | otevření se shellem 2,6–3,8 s; prázdný seznam 2,4–3,8 s (rozptyl běhů); kontrola souborů doběhne během otevření | – |

**PF-01 – synchronní otevření záložky Prismu (výkonový nález, ne vada).** Otevření záložky blokuje vlákno UI 1,3–2,7 s
(dočasné měření, kód vrácen): ~1,3–2 s tvoří konstrukce `ConverterSettingsPanel` (326 ovládacích prvků všech
editorů kroků; ~30 `FluentComboBox` si vytváří okenní handle již v konstruktoru), zbytek konstruktoru pracovní plochy
~150 ms, obnova seznamu 5000 položek do 0,1 s. Nejde o regresi z měřitelného dřívějšího stavu (dřív neměřeno), funkčně
se nic neděje špatně. Odstranění (líná konstrukce editorů kroků, odložené handle) je refaktoring UI mimo rozsah IC-F;
doporučeno jako samostatný požadavek do backlogu (kandidát pro ADX nebo technický dluh Prismu).

## 5. Bezpečnost a integrita dat

Nová sada `RadimHub.Tests --prism-icf-security` (`IcfSecurityTests`) na skutečných odkazech souborového systému;
každý scénář vypíše `VERDICT:` VERIFIED / NOT VERIFIED s důvodem.

| Scénář | Výsledek |
| --- | --- |
| S1 programová konverze ze složky přes junction s junction cyklem uvnitř | **VERIFIED** – 4 zdroje právě jednou (cyklus se nenásleduje), 4 výstupy jen ve výstupní složce, SHA-256 zdrojů beze změny |
| S2 výstupní složka je junction na složku zdrojů, Přepsat, PNG → PNG se stejnými názvy | **VERIFIED** – žádný originál nepřepsán; engine cíle rozpozná jako zdroje dávky a výstupy očísluje (`s0 (1).png` …) |
| S3 přejmenování přes junction a souboru s hardlinkem | **VERIFIED** – přejmenováno ve skutečné složce, obsah beze změny, druhý název hardlinku zůstal se stejným obsahem, nic navíc nevzniklo |
| S4 symbolické odkazy | **NOT VERIFIED** – prostředí nesmí vytvářet symbolické odkazy (1314, bez `SeCreateSymbolicLinkPrivilege` a vývojářského režimu). Totéž platí pro enginové testy C1 se symlinky (NOT VERIFIED). Kód odmítá přejmenování reparse pointů a publikaci na ně (ověřeno kódem a junction scénáři) |
| S5 kontrola obnoveného seznamu za přesměrovaným junction | **VERIFIED** – jiný soubor pod stejnou cestou = Změněn, chybějící = Chybí; dávka se sama nespustí (IC-E6) |
| S6 síťová cesta (`\\localhost\X$`, loopback SMB) | **VERIFIED odmítnutí** – mimo deklarovanou podporu enginu (C4d otevřená): „Síťové dávkové čtení čeká na dokončení SMB kvalifikace identit a zámků; úložiště nebylo změněno.“, nic nezapsáno, zdroj beze změny. Skutečný vzdálený server SMB/NAS **NOT VERIFIED** (mimo podporu i prostředí) |

Sada prošla 6/6 (`regression/prism-icf-security-2.log`). První běh (`prism-icf-security.log`) měl dvě chyby testu, ne produktu:
S2 porovnával celou složku, takže nové očíslované výstupy vedle originálů vykázal jako „přepsání“ (opraveno na kontrolu
každého originálu, výstupy vypsány); S6 předpokládal, že engine síťovou cestu přijme.

Mechanismy IC-E (revize seznamu, evidence se SHA-256, úklid úložiště, záznam startu dávky, koordinace se zálohou,
neměnný rozsah dávky, ochrana originálů a publikovaných výsledků) dokládají sady `--prism-ice` (IC-E6 až IC-E8)
a enginové sady C1–C4, D2, CSV v regresi (kap. 7); přehled mechanismů a testů je v [PRISM_IC_E](PRISM_IC_E.md) kap. 5.3j.

## 6. Nálezy a opravy

**F-01 – Přeskočit při souběžné rezervaci názvu zapsalo očíslovaný výstup (oprava, engine).** Selhání sady
`RadimHub.ImageBatch.Tests` „C2 12 concurrent batches targeting one name Skip“: 2 dokončené položky (`x.png`
a `x (1).png`) místo 1 dokončené a 11 přeskočených. Příčina (`OutputPlanning.Assign`, od IC-B5): plánovač ověří, že je
název volný, a teprve pak ho rezervuje; když ho mezitím zarezervuje jiná běžící operace, zvolil další volné číslo pro
všechny politiky kromě Přepsat – tedy i pro Přeskočit, které nikdy číslovat nemá. Nic se nepřepsalo (rezervace
a publikace bez nahrazení to vylučují), ale porušila se zvolená politika a vznikl soubor navíc. Závislé na časování,
proto v dřívějších bězích test procházel. Oprava: při Přeskočit se položka v této situaci přeskočí se stejnou
zprávou jako při rezervaci zjištěné předem („Cíl je rezervován jinou běžící operací; nebyl přepsán.“); Číslovat
a Přepsat beze změny (číslují). Nový deterministický test „C2 name reserved between check and reservation“ (3
politiky) s interním háčkem `BatchTestHooks.BeforeReserve` – bez opravy selže (`imagebatch-default-nofix.log`),
s opravou projde.

Další zjištění bez vady produktu: přechodné držení snímku 30–60 ms po výsledku (kap. 3), PF-01 (kap. 4), handle pinů
zdrojů (kap. 3).

## 7. Testovací infrastruktura

- **C3 module navigation** (`RadimHub.ImageBatch.Tests`): scénář běží celý ve vlastním vlákně STA (pomocník
  `BatchTests.Sta`); smysl a rozsah beze změny (otevření modulu, navigace domů a zpět se zachovanou dávkou, ochrana
  `Dispose`, vypnutí hostitele a zrušení dávky). Výsledek PASS (dřív vždy FAIL „Registrace DragDrop se nezdařila“).
- **NOT VERIFIED místo FAIL u chybějícího oprávnění:** testy symlinků v `RadimHub.ImageBatch.Tests` hlásí při chybě 1314
  `NOT VERIFIED` s důvodem; souhrn `RESULT: x passed, y failed, z not verified`, JSON zprávy má `notVerified`;
  návratový kód 0 = vše prošlo, 1 = selhání, 2 = nic neselhalo, ale část neověřena. Jiná chyba vytvoření odkazu je
  dál FAIL. Test se tím neoslabuje: neověřený scénář se nikdy nezapočte jako úspěch.
- **Nestabilní UI testy a fyzický vstup:** testy nepoužívají fyzickou myš ani klávesnici (žádné `SendInput`,
  `SendKeys`, `Cursor.Position`); editor ořezu čte `Control.ModifierKeys`, a proto pomocník od IC-E8 čeká na uvolnění
  fyzicky držené klávesy. UI sady sdílejí interaktivní plochu – zásah do oken během běhu je může ovlivnit.
- **Interní testovací háčky:** v produkčních sestaveních je 54 výskytů `…ForTest` (Prism) a `BatchTestHooks` (engine);
  jsou `internal`, dostupné jen testovacím sestavením přes `InternalsVisibleTo`, bez vlivu na chování, když nejsou
  nastavené. IC-F přidalo jediný (`BeforeReserve`). Doporučení: ponechat; při budoucím rozšiřování preferovat háčky
  na úrovni služeb.
- **PASS / FAIL / NOT VERIFIED:** `--prism-shell-live` (od IC-E7.1) a nové `--prism-icf-security` hlásí jednotlivé
  kontroly VERIFIED / NOT VERIFIED; `RadimHub.ImageBatch.Tests` nově NOT VERIFIED (viz výše).

## 8. Závěrečná regrese (nově naměřeno 9. 12. 2026)

Rozsah: kompletní funkční a UI sady všech testovacích projektů, jejichž kód nebo závislosti modernizace Prismu
(IC-B až IC-F) mění: engine, FileNaming, ImageDownloading, Prism, Controls, Profiles, Backup, Restore a jejich
konzumenti (Shell, Rozcestník, Kalendář, XML Feed Explorer / Synapse, nastavení, profily, záloha a obnova).
Sestavení celého řešení Debug bez chyb a upozornění. Spouštěč `artifacts/icf/run-regression.sh`, logy
`artifacts/icf/regression` (souhrn `summary.txt`).

**`RadimHub.Tests`**

| Sada | Výsledek | Sada | Výsledek |
| --- | --- | --- | --- |
| výchozí | 76/76 | `--ui` | 92/95 → viz níže |
| `--shell-ui` | 13/13 | `--review-ui` | 6/6 |
| `--radimnexus` | 46/48 → viz níže | `--branding` | 6/6 |
| `--module-design` | 14/15 → viz níže | `--fluent-controls` | 2/3 → po opravě testu 3/3 |
| `--fluent-combo` | 2/2 | `--rozcestnik-theme` | 10/10 |
| `--rozcestnik-group-spacing` | 1/1 | `--module-layout-f11` | 4/4 |
| `--xml-feed-explorer-f1` | 5/5 | `--settings-ui` | 5/5 |
| `--settings-backup-ui` | 1/1 | `--settings-rozcestnik` | 12/14 → po opravě testu 14/14 |
| `--settings-rozcestnik-b31` | 5/5 | `--settings-shell` | 7/7 |
| `--settings-integration` | 13/13 | `--settings-composition` | 22/22 |
| `--settings-imageconverter` | 34/34 | `--settings-xml-lifecycle` | 12/12 |
| `--settings-xml-export` | 12/12 | `--settings-xml-restore` | 62/62 |
| `--settings-xml-catalog-apply` | 9/9 | `--settings-xml-catalog-rollback` | 8/8 |
| `--settings-xml-file-rollback` | 12/12 | `--settings-xml-catalog-publish` | 6/6 |
| `--settings-xml-workspace-apply` | 7/7 | `--settings-xml-live-validation` | 7/7 |
| `--preview-panel` | 1/1 | `--converter-workspace-release` | 1/1 |
| `--file-list` | 1/1 | `--image-batch-layout` | 1/1 |
| `--image-batch-ui` | 25/25 | `--image-batch-retry` | 5/5 |
| `--image-workspace` | 28/28 | `--image-redesign` | 18/18 |
| `--prism-pipeline` | 9/9 | `--prism-conversion` | 4/4 |
| `--prism-icc --ui` | 14/14 | `--prism-icd --ui` | 28/28 |
| `--prism-ice` | 43/43 | `--prism-icf-security` | 6/6 (5 VERIFIED, 1 NOT VERIFIED) |
| `--prism-shell-live` | 5 × VERIFIED (kap. 9) | `--prism-icf-measure` | 9/9 (kap. 3, 4) |

**Ostatní projekty**

| Sada | Výsledek |
| --- | --- |
| `RadimHub.ImageBatch.Tests` výchozí | 40 passed, 0 failed, 2 not verified (symlinky, 1314); C3 nově PASS; nové testy F-01 3/3 |
| ImageBatch `--csv-safety`, `--d2`, `--d2d`, `--e1`, `--c4` | 12/12, 18/18, 8/8, 1/1, 21/21 |
| ImageBatch `--icb`, `--icb-pipeline`, `--icc`, `--icd` | 17/17, 3/3, 19/19, 23/23 |
| ImageBatch `--ice-preview`, `--ice-crop`, `--ice-naming`, `--ice-dryrun` | 4/4, 3/3, 5/5, 2/2 |
| `RadimHub.ImageProcessing.Tests` | 175/175 |
| `RadimHub.ImageDownloading.Tests --checks-only` | 8 sad PASS |
| `RadimHub.Backup.Tests`, `RadimHub.Profiles.Tests`, `RadimHub.Restore.Tests` | 14/14, 14/14, 33/33 |
| `RadimHub.Kalendar.Tests` data, `--restore`, `--ui` | 44/44, 11/11, 40/40 |

**Rozbor selhání:**

- Zastaralé testy (opraveno, smysl zachován): `--settings-rozcestnik` „SPB-07B common 19“ a „common 22“ očekávaly
  8 částí globální zálohy; IC-D (RH-026) přidalo devátou `imageconverter.assets`. Náhled obnovy obsahuje všech 9 bez
  konfliktů (diagnostický výpis), test opraven na 9 → 14/14. `--fluent-controls` „Shared controls in both module themes“
  vybíral záložku Výstup jako poslední; za ní je od IC-D Knihovna – test vybírá záložku, která pole obsahuje → 3/3.
  Obě sady se v IC-D ani IC-E nespouštěly (poslední běh IC-B).
- Prostředí (opakování prošlo): „UI: item card clicks open…“ – bod kliknutí zakrylo okno cizí aplikace (NorisWin32);
  `--ui --only "item card"` 2/2. „RN-02.1 close button, middle click and drag & drop…“ – po zrušeném tažení klik
  neaktivoval; opakování `--radimnexus --only "RN-02.1"` 17/17.
- Nesouvisející (kód beze změny proti `main`, `git diff 34698ec..` pro Shell, Rozcestník a dotčené části testů je
  prázdný): „RN-03.1 home grows with the area at 100–200 %“ – „Grid leaves the area unused at Dark 4 100 % 2544×1271“,
  opakovaně stejně (rozložení domovské obrazovky při logické ploše větší než monitor 1920 × 1080);
  „UI: sidebar uses accessible vector artwork… – Workspace header version is stale“ (záhlaví Pathfinderu, v `--ui`
  i `--module-design`). Dál nezkoumáno podle AGENTS.md; doporučeno ověřit na `main` mimo Prism.

**Neprovedeno a proč:** `RadimHub.XmlFeeds.Tests` a `RadimHub.XmlProcessing.Tests` (projekty nezávisí na žádné
změněné komponentě, kód beze změny proti `main`); benchmarky a měření mimo Prism (`rozcestnik-perf`,
`--settings-xml-qualification`, XmlFeeds `bench`); `--settings-published` a průchody Synapse F2 nad publikovaným
kandidátem (vyžadují ruční přípravu kandidátu, Synapse používá jen nezměněné cesty FileNaming a ImageDownloading,
pokryté sadami `--xml-feed-explorer-f1` a `RadimHub.ImageDownloading.Tests`); `csv-excel-probe` (vyžaduje Excel).

## 9. Uživatelská kvalifikace

| Oblast | Výsledek |
| --- | --- |
| Světlý a tmavý motiv | `--image-redesign`, `--prism-icd --ui`, `--prism-ice` (snímky obou motivů), `--fluent-controls` (oba motivy modulu) – prošly |
| Kompaktní a standardní rozložení, nejmenší okno | `--image-redesign` D3 Geometry (tři velikosti), `--image-batch-layout`, IC-E8 lišta filtrů v nejmenším okně – prošly |
| DPI | logické měřítko 100–200 % (`--image-redesign`, IC-E8 test lišty filtrů v `--prism-ice`, `--module-layout-f11`) – prošlo. **NOT VERIFIED:** fyzický přechod mezi monitory s různým DPI (oba monitory 1920 × 1080 při 96 DPI) |
| Klávesnice | zkratky IC-E7 (Ctrl+F, Esc, Enter, Ctrl+Shift+C, Del, Ctrl+Enter), Alt+šipky v pořadí kroků, editor ořezu klávesnicí – v `--prism-ice` a `--prism-icc --ui` prošly |
| Záložky | zavření a znovuotevření (`--prism-ice` IC-E8 scénář 3, IC-E6), 30 cyklů M5 bez úniku; `--shell-ui`, `--radimnexus` (RN-02.1 po opakování) |
| Integrované postupy IC-E | IC-E8 scénáře 1–5 v `--prism-ice` 43/43 |
| `ShellLocations` (skutečný shell) | jednotlivě: **VERIFIED** zobrazit originál v Průzkumníku; **VERIFIED** zobrazit výsledek v Průzkumníku; **VERIFIED** otevřít originál (Fotky); **VERIFIED** otevřít výsledek (Fotky); **VERIFIED** chybějící výsledek otevře existující složku. INFO: asociace .png/.jpg „none (0x80070483)“ (UWP Fotky), ověřeno nalezeným oknem. **NOT VERIFIED:** jiný výchozí program, síťová umístění |
| Vizuální kontrola | snímky `--prism-ice` a `--fluent-controls` (`artifacts/icf/shots`); produktové UI se v IC-F nezměnilo – převzaty kontroly IC-E8 (`artifacts/ice/shots/e8`) |

## 10. Příprava vydání

**Distribuce (měřeno ze stejného stromu, Release win-x64, symboly vypnuté):**

| | Framework-dependent (současná) | Self-contained |
| --- | --- | --- |
| Soubory / velikost | 235 souborů, 76 MiB | 501 souborů, 166 MiB |
| ZIP (Compress-Archive) | 50,2 MiB | 97,7 MiB |
| Předpoklad na cílovém PC | .NET 10 Desktop Runtime x64 (NETCore.App a WindowsDesktop.App 10.0.x) | nic; runtime 10.0.14 přibalen |
| Aktualizace runtime | bezpečnostní opravy .NET přes Windows Update / instalátor runtime | jen novým vydáním RadimHubu |
| Lock soubory | `RestoreLockedMode=true` projde | vyžaduje runtime packy mimo lock soubory (publikováno bez uzamčeného režimu jen pro měření; lock soubory nezměněny) |
| Kompatibilita s dosavadní distribucí | totožná (kopie adresáře, `RadimHub.Shell.exe`) | stejné spuštění, jiná sada souborů; data a cesty beze změny |

Spuštění self-contained balíčku se neověřovalo (spuštění Shellu by použilo skutečnou datovou složku uživatele).
**Doporučení:** pro místní testování a nejbližší vydání ponechat framework-dependent (menší, opravy runtime přes
systém, uzamčený restore, beze změny pro uživatele). Self-contained zvážit jako druhý, volitelný balíček pro počítače
bez možnosti instalovat runtime; vyžadovalo by doplnit runtime packy do lock souborů a ověřit spuštění v izolované
datové složce. Distribuční strategie se bez schválení nemění.

**Návrh verzí (SemVer a AGENTS.md; v IC-F se verze neměnily, schváleny a provedeny v IC-RELEASE 9. 12. 2026):**

| Komponenta | Nyní | Návrh | Důvod |
| --- | --- | --- | --- |
| Prism (`ImageConverter.Module`) | 0.6.0 | **0.7.0** | rozsáhlé nové funkce IC-B až IC-E (pipeline, geometrie, grafika, cílová velikost, náhledy, názvy, přejmenování, URL, pracovní seznam, filtry), profily v2 s jednosměrnou migrací (v řadě 0.x MINOR) |
| `RadimHub.ImageProcessing` | 0.1.1 | **0.2.0** | nová veřejná API (pipeline, náhledy, `PreviewAsync`, pojmenování, ořez, grafika, cílová velikost) a oprava F-01 |
| `RadimHub.FileNaming` | bez `<Version>` (sestavení 1.0.0) | **doplnit `<Version>1.1.0</Version>`** a CHANGELOG | nové veřejné typy `FileNameTemplate`, `FileRenameRule`; dnes porušuje pravidlo „každá komponenta má verzi v .csproj“ |
| `RadimHub.Controls` | 0.2.0 | **0.3.0** | nová veřejná komponenta `ShellLocations` |
| `RadimHub.Backup` | 1.1.0 | **1.2.0** | adaptéry s minimální podporovanou verzí payloadu a jeho upgradem při obnově (`MinimumPayloadVersion`, IC-B B3), zpětně kompatibilní |
| `RadimHub.Profiles` | 1.0.0 | **1.1.0** | `ProfileFamily` čte starší verze payloadu s upgradem a `ProfileStore` je při prvním zápisu převede s ověřenou kopií originálu (IC-B B3), zpětně kompatibilní |
| `RadimHub.ImageDownloading` | bez `<Version>` | beze změny | změněn jen projektový soubor (`InternalsVisibleTo`) |
| Shell, Core, Contracts, Storage, Restore, Integration, ostatní moduly | – | beze změny | kód beze změny |

**Návrh záznamů CHANGELOG (vložen do CHANGELOG komponent v IC-RELEASE, u Prismu rozepsán na celý rozsah IC-B až IC-F):**

- Prism 0.7.0: volitelná posloupnost úprav s pevnou kostrou a profily v2 (IC-B); rozměry, poměr stran, ruční
  a automatický ořez, plátno, okraje, algoritmy převzorkování, nemodální panel nastavení (IC-C); knihovna grafických
  podkladů, krok Vložit grafiku, cílová velikost souboru, balíček profilu a záloha podkladů (IC-D); náhled skutečného
  výsledku a porovnání, grafický editor ořezu, šablony názvů, plán dávky bez zápisu, hromadné přejmenování zdrojů,
  import z URL, pracovní seznam s obnovou a historií, hledání, filtry, rozsah dávky a kontextové akce (IC-E).
- ImageProcessing 0.2.0: pipeline operací, geometrie, grafika a cílová velikost; `ImagePreviewRenderer`;
  `PreviewAsync`; šablony výstupních názvů; oprava: politika Přeskočit při souběžné rezervaci názvu jinou operací
  položku přeskočí (dřív očíslovala výstup).
- FileNaming 1.1.0: `FileNameTemplate` a `FileRenameRule`.
- Controls 0.3.0: `ShellLocations` (zobrazit v Průzkumníku, otevřít soubor a složku bez příkazové řádky).
- Backup 1.2.0: adaptéry s minimální podporovanou verzí payloadu a jeho upgradem při obnově.
- Profiles 1.1.0: rodina profilů čte starší verze payloadu s upgradem; první zápis převedené knihovny ponechá ověřenou kopii originálu.

## 11. Připravenost integrace do `main`

- Zdrojový kód: `main` od rozvětvení nezměnil nic v `src` ani v testech; sloučení kódu je bez konfliktu.
- Dokumentace: jediný překryv je `docs/ROADMAP.md` (`main` = ROADMAP 3.0). Sloučit věcně podle poznámky v ROADMAP
  na `main` („zachovat změny obou větví… nepřepisovat celý ROADMAP.md starší kopií“): převzít ROADMAP 3.0 z `main`
  a do ní přenést stav řádků Prismu z této větve (IC-E uzavřeno po review, IC-F kvalifikace, RH-003 až RH-076 podle
  větve, RH-027 v backlogu), zachovat Mastermind (RH-065), Backup V2, Singularity, Calendar (RH-077), Disk Explorer
  a ostatní plánování; ověřit úplnost RH-ID a odkazů na dokumenty Prismu.
- Před merge: nezávislé review IC-F, rozhodnutí o verzích (kap. 10) a o RN-03.1 / záhlaví Pathfinderu (nesouvisející
  selhání, ověřit na `main`).

## 12. Stav předání

**Stav:** IC-F provedeno 9. 12. 2026. Nezávislé review IC-F skončilo **podmíněným GO**; podmínky (ověření RN-03.1
a záhlaví Pathfinderu na `main`, verze a CHANGELOG, věcné sloučení s ROADMAP 3.0, kvalifikace na druhém počítači)
převzalo a splnilo [IC-RELEASE](PRISM_IC_RELEASE.md). **IC-F je uzavřeno**; vydání verzí a integrace do `main` popisuje
IC-RELEASE. Text níže je stav předání IC-F před review.

**Dokončeno:** měření prostředků a výkonu (kap. 3, 4); bezpečnostní kvalifikace na skutečných odkazech (kap. 5);
oprava F-01 s testem (kap. 6); C3 v STA a NOT VERIFIED v `RadimHub.ImageBatch.Tests` (kap. 7); kompletní regrese
(kap. 8); UI kvalifikace včetně skutečného shellu (kap. 9); porovnání distribucí, návrh verzí a CHANGELOG (kap. 10);
příprava integrace (kap. 11); aktualizace PRISM_AUDIT, PRISM_IC_E, IMAGE_PROCESSING_ARCHITECTURE,
IMAGE_CONVERTER_USER_GUIDE a ROADMAP (jen řádky Prismu a revize). SETTINGS_PROFILES_BACKUP beze změny (IC-F
nemění nastavení, profily ani zálohy; obnova podkladů je tam popsána od IC-D).

**Změny kódu IC-F:** `src/RadimHub.ImageProcessing/OutputPlanning.cs` (F-01), `ImageBatchEngine.cs` (předání háčku
`BeforeReserve`); testy `RadimHub.ImageBatch.Tests` (C3 v STA, NOT VERIFIED, test F-01), `RadimHub.Tests`
(`IcfMeasureTests`, `IcfSecurityTests`, přepínače `--prism-icf-measure` a `--prism-icf-security`, dva zastaralé testy
z IC-D upraveny).

**Testy:** kap. 8 (vše nově naměřeno 9. 12. 2026). Po opravě F-01 proběhly všechny sady enginu, jeho konzumentů
a Prismu; testy upravené po hlavním běhu (`--settings-rozcestnik`, `--fluent-controls`, `--prism-icf-security`)
spuštěny znovu samostatně.

**Známé chyby a omezení:** nesouvisející selhání RN-03.1 a „Workspace header version is stale“ (kap. 8); PF-01
(kap. 4); souhrnná paměť souběžných programových dávek bez stropu (kap. 3); omezení IC-E (PRISM_IC_E kap. 5.4).
**Neověřeno:** symbolické odkazy (oprávnění), skutečný vzdálený server SMB/NAS (mimo podporu), fyzický přechod DPI
mezi monitory, spuštění self-contained balíčku, jiný výchozí program než Fotky, XmlFeeds/XmlProcessing (nedotčené).

**Sestavení:** finální Release win-x64, framework-dependent, ze zdrojů commitu `9da4902` stejným příkazem jako v IC-E
(uzamčený restore, bez symbolů): bez chyb, lock soubory beze změny, 235 souborů, `ProductVersion` Shell i Prism
`0.6.0+9da4902…` (verze beze změny). Zrcadleno do `artifacts/current`, SHA-256 všech 235 souborů shodné s výstupem
publikace; `RadimHub.Shell.exe` `16042CA4…D032A`, `RadimHub.ImageProcessing.dll` `AE26EFBD…C64DF`,
`ImageConverter.Module.dll` `3AE3D637…DB644`. Mezivýstupy publikace smazány. Na skutečných uživatelských datech se
sestavení nespouštělo. Logy, měření a snímky:
`artifacts/icf/logs`, `artifacts/icf/regression`, `artifacts/icf/shots`; Git je nepřenáší, na jiném počítači je
potřeba nové sestavení.

**Doporučený další krok:** nezávislé review IC-F; rozhodnutí o verzích (kap. 10), o PF-01 (backlog) a o
nesouvisejících selháních Shellu; poté vydání verzí a věcné sloučení s ROADMAP 3.0 v `main` (kap. 11).

## 13. Výsledek review a vydání (IC-RELEASE, 9. 12. 2026)

- Review IC-F: podmíněné GO. Podmínky splněny v [IC-RELEASE](PRISM_IC_RELEASE.md).
- Nesouvisející selhání z kap. 8: „Workspace header version is stale“ selhává stejně na čistém `main` (existující
  nedostatek, pravděpodobně zastaralé očekávání testu po RN-06); RN-03.1 na druhém počítači (2560 × 1440) prochází na
  `main` i na větvi – environmentální vada testu (pevná mez 2560 × 1440 místo skutečné pracovní plochy). Ani jedno není
  regrese Prismu; oba body v ROADMAP „Technický dluh“.
- Nově ověřeno na druhém počítači: symbolické odkazy (S4 a C1 VERIFIED, vývojářský režim), jiný výchozí program
  (Paint.NET). Neověřené scénáře z kap. 12 jinak trvají.
- Verze podle kap. 10 vydány beze změny návrhu; PF-01 a podmínka RH-041 evidovány v ROADMAP.
