# AR-08 – Závěrečná kvalifikace Archivistu

Stav: **20. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `44f83d8` (AR-07B)

**Autorský verdikt: CONDITIONAL GO pro AR-09.** Známá blokující vada nezbývá. Před AR-09 je potřeba závěrečné nezávislé review a rozhodnutí o P-47 a P-48. Ostré použití je dál podmíněné zkouškou na skutečném NAS, přeměřením tisku a samostatně schváleným převodem sbírky.

Závěrečné nezávislé review commitu `fd11bc7` našlo tři nálezy v záloze a obnově médií. Jsou opravené, viz [kapitola 12](#12-ar-09-review-fix), a čekají na nezávislé ověření.

Dokument je pro uživatele, pro nezávislé závěrečné review a jako podklad pro AR-09.

## 1. Schválené zadání

Uživatel 20. 12. 2026 schválil společnou realizaci AR-07B-REVIEW-FIX a AR-08 bez mezilehlé brány.

| Část | Obsah |
| --- | --- |
| **AR-07B-REVIEW-FIX** | Nálezy RV-01 až RV-04 prvního nezávislého review, ke každému regresní a mutační test. Výsledek je v [AR-07B, kapitola 10](ARCHIVIST_AR07B.md#10-ar-07b-review-fix) |
| **08A** | Funkční parita s PostcardCollector 1.7.0 podle schválené matice |
| **08B** | Data a kompatibilita, bez ostré migrace a bez nového importního nástroje |
| **08C** | Vyhodnocení dřívějších měření výkonu, opakovat jen dotčená nebo chybějící |
| **08D** | Vizuální kontrola hlavních obrazovek, oprava skutečných vad, žádný redesign |
| **08E** | Bezpečnost, spolehlivost a uzavření nálezů dřívějších review |
| **Integrace** | Rozbor konfliktů s aktuálním `main` a doporučené řešení pro AR-09, bez sloučení |
| **Brána** | Release win-x64, nové testy, datová a UI sada Archivistu, dotčená integrace Backup V2, izolovaný kandidát v `artifacts/ar08/` |

**Schválené výjimky:** zkouška na skutečném NAS a fyzický tisk zůstávají NOT RUN. Starší selhání `backup-v2-lab boundary` se eviduje zvlášť. Ostrá migrace schválená není.

**Mimo rozsah:** AR-09, sloučení do `main`, vydání, změna `artifacts/current`, nové funkce. Vyžadují samostatný souhlas.

Všechno běželo na syntetických datech v izolovaných profilech.

## 2. Výsledek

| Část | Výsledek |
| --- | --- |
| AR-07B-REVIEW-FIX | RV-01 až RV-04 opravené, s regresními a mutačními testy. Uzavřít je může až nezávislé review |
| 08A Parita | 44 ze 49 položek implementovaných, 2 nahrazené, 1 se nepřenáší. **P-47 a P-48 čekají na rozhodnutí** |
| 08B Data | Bez nálezu. Doplněný test tří obrazových formátů, který chyběl |
| 08C Výkon | Nalezené a opravené zpomalení prvního otevření modulu |
| 08D Vzhled | Osm vad opravených |
| 08E Bezpečnost | Bez nového nálezu. Review AR-06c se má ještě zopakovat |

## 3. 08A – Funkční parita

Doklad ke každé položce je v [matici parity](../migration/archivist/PARITY.md).

| Stav | Počet | Položky |
| --- | --- | --- |
| Implementováno | 44 | P-01 až P-40, P-43 až P-46. U P-43 a P-46 chybí fyzické přeměření tisku |
| Nahrazeno | 2 | P-41 automatické přejmenování → schválené ruční sjednocení R3. P-49 automatické ukládání → výslovné uložení |
| Nepřenáší se | 1 | P-42 druhé úložiště obrázků v prohlížeči |
| Částečně | 1 | P-47: import je v aplikaci, export pro 1.7.0 jen v příkazové řádce `migration/archivist/cli` |
| Chybí | 1 | P-48: export výběru jako holý seznam |

P-11 byla v matici omylem „Částečně“. Obrázky se připojují od AR-06a a poloha se upravuje od AR-06b.

P-47 a P-48 se neimplementovaly, protože AR-08 nové funkce nepovoluje. Částečná funkce původní aplikace (P-15, součásti nejde odebrat ani přeřadit) zůstává stejná jako v 1.7.0.

Rozhodnutí R1, R2 a R5 zůstávají otevřená, viz [kapitola 11](#11-rizika-a-otevřená-rozhodnutí).

## 4. 08B – Data a kompatibilita

Doklady jsou z celé datové sady, která v této etapě proběhla znovu.

| Oblast | Doklad |
| --- | --- |
| Import z 1.7.0 | Všechny vzorové soubory se z nativního katalogu složí zpět hodnotu po hodnotě. Platí i pro neznámá pole, velká čísla a pořadí |
| Zpětný export pro 1.7.0 | Výstup ověřený skutečným kódem 1.7.0, ztráty se vyjmenují a vyžadují souhlas |
| Kolekce, Wishlist, štítky, místa | Nerozhodnuté a nejednoznačné vazby se nikdy nedomýšlejí ani nemažou |
| Vazby na obrázky | 33 vzorových cest a dalších 40, odkazy, zámky a soubory jen v cloudu |
| Uložení | Plný disk, zrušení, souběžní zapisující i vnější změna nechají původní katalog |
| Místní nastavení a žurnál R3 | Poškozený a starší žurnál, zotavení, odložení bez smazání |
| Backup V2 | Katalogy jako komponenta, starší archiv bez Archivistu, párování otiskem. Formát ani limity se nezměnily |
| Obrazové formáty | JPEG, PNG, WebP, GIF a BMP jako dřív. **Nový test** dekóduje i TIFF, AVIF a HEIC, které dokumentace uváděla bez dokladu |

**Skutečný export** je jen analyzovaný ([stav R5](ARCHIVIST_ROADMAP.md#stav-r5)): 500 záznamů bez ztrát a konfliktů, z 536 obrázků 513 na uvedené cestě, 20 podle názvu jinde a 3 nenalezené. Ostrý převod neproběhl.

## 5. 08C – Výkon

### 5.1 Nález: pomalé první otevření

Měření galerie a editoru pocházelo z AR-05b, tedy před mapou, tiskem a nastavením. Zopakované neprošlo vlastním limitem: při otevření modulu okno neodpovídalo 1,1 až 1,2 s místo dřívějších 0,7 s.

Příčinou byly stránky Tisk štítků a Nastavení, které se sestavovaly hned při otevření. Nyní vzniknou až při první návštěvě. Nový test hlídá, že mají i potom správný motiv a velikost při 100, 150 a 200 %.

| Okno neodpovídá při otevření | AR-05b | před opravou | po opravě |
| --- | --- | --- | --- |
| 3 000 záznamů | 670 ms | 1 174 ms | 678–765 ms |
| 10 000 záznamů | 656 ms | 1 096 ms | 701 ms |

Část času se přesunula na první návštěvu: stránka Tisk štítků se s 3 000 záznamy poprvé otevře za 1,2 s místo 0,8 s.

### 5.2 Galerie, editor a hromadné úpravy

Mediány po opravě, Release na vývojovém počítači.

| Operace | 3 000 záznamů | 10 000 záznamů |
| --- | --- | --- |
| otevření katalogu | 1,7 s | 3,2 s |
| výběr záznamu | 25 ms | 25 ms |
| hledání, filtr, řazení | 63 ms | 77 ms |
| otevření editoru | 143 ms | 147 ms |
| úprava a uložení | 1,0 s | 2,3 s |
| hromadná úprava všech záznamů | 1,3 s | 2,8 s |
| paměť po otevření / po práci | 95 / 209 MiB | 209 / 573 MiB |

Dlouhé operace běží mimo okno, nejdelší odmlka po otevření byla 0,3 s. V jednom ze čtyř běhů s 3 000 záznamy se jednou objevila odmlka 0,8 s při filtrování a běh neprošel limitem 0,5 s. Další tři běhy prošly, nejdelší odmlka filtrování v nich byla 0,1 s. Příčina špičky není známá.

### 5.3 Ostatní

| Část | Výsledek | Původ |
| --- | --- | --- |
| Statistiky | otevření 0,2 s, i 10 000 záznamů | nově |
| Náhledy a prohlížeč | první náhledy do 0,3 s, prohlížeč 0,1 s | nově |
| Mapa, 1 000 značek | otevření 0,1 s, 17–19 ms na snímek | nově |
| Tisk, náhled 3 000 záznamů | první otevření 1,2 s, strana 15 ms | nově |
| Záloha médií na SSD | beze změny 3,2 s, s ověřením obsahu 26 s, obnova 155 s | nově, [AR-07B](ARCHIVIST_AR07B.md#104-výkon-po-opravách) |
| Záloha médií na HDD a 10 000 záznamů | [AR-07B, kapitola 7](ARCHIVIST_AR07B.md#7-výkon) | převzato, před opravami RV |
| Záloha a obnova katalogu v Backup V2 | [AR-07A](ARCHIVIST_AR07A.md) | převzato, kód se nezměnil |

## 6. 08D – Vizuální kvalifikace

Zkontrolované snímky: galerie s detailem, editor všech pěti typů, kolekce, Wishlist, štítky, místa, statistiky, mapa, výběr polohy, tisk, prohlížeč, nastavení, záloha a obnova médií. Tmavý i světlý motiv, 1280 × 860 a 840 × 600, vybrané obrazovky i při 125 až 200 %.

| Vada | Oprava |
| --- | --- |
| Detail a Diagnostika psaly „UNKNOWN“ a slibovaly náhledy v další etapě | Srozumitelný text s odkazem na Diagnostiku a párování obrázků |
| Diagnostika radila zálohovat obrázky jen vlastními silami | Uvádí i Nastavení → Záloha médií |
| Dialog Složka médií tvrdil, že Archivist obrázky nezobrazuje a do složky nic nekopíruje | Text odpovídá skutečnosti |
| Statistiky měly v tmavém motivu bílý posuvník | Posuvník podle motivu, stejně i na kartě mapy |
| Statistiky po otevření nebo zmenšení okna nabízely zbytečný vodorovný posuvník | Opravené, hlídá to test |
| Mapa měla mezi dlaždicemi tmavé čáry | Dlaždice se kreslí na celé pixely |
| Diagnostika obrázků a Sjednotit názvy měly v tmavém motivu bílou hlavičku tabulky | Hlavička podle motivu |
| Tytéž tabulky měly bílé posuvníky | Posuvníky podle motivu |

Vyšší měřítka obrazovky testy jen napodobují. Na skutečném displeji se 150 % se modul nezkoušel. V napodobeném měřítku mají některá pole na stránkách Tisk a Nastavení nestejnou výšku a záložka „Nastavení“ se krátí. Stejné to bylo i před AR-08, na funkci to vliv nemá.

## 7. 08E – Bezpečnost a spolehlivost

| Oblast | Stav |
| --- | --- |
| Ochrana originálů | Testy porovnávají SHA-256 před operací a po ní. Originály mění jen ruční sjednocení názvů |
| Chyby, zrušení, přerušení | Chyba v každém kroku zálohy a obnovy, plný disk, ukončený proces |
| Souběh a zámky | Jeden zapisující i mezi procesy, pevné pořadí zámků, obnova aplikace počká na rozepsaný záznam |
| Izolace profilu | Kandidát bez přesné cesty svého profilu skončí kódem 64 a nic nezapíše |
| Pravdivý výsledek | Rychlá záloha se nevydává za ověřenou, neúplná se označí, odpojený disk není důkaz úklidu |

**Uzavření dřívějších review**

| Etapa | Stav nálezů |
| --- | --- |
| AR-03, AR-04, AR-05a, AR-05b, AR-05c | uzavřené |
| AR-06a, AR-07a | uzavřené nezávislým GO |
| AR-06b | uzavřené, poslední nález RV-03 při review AR-06c |
| AR-06c | RV-01 až RV-03 opravené, **opakované review zatím neproběhlo** |
| AR-07b | RV-01 až RV-04 opravené. Závěrečné review našlo AR08-RV-01 až RV-03, opravené v [kapitole 12](#12-ar-09-review-fix), **čekají na ověření** |

Autorská kontrola není nezávislé review.

## 8. Testy

### 8.1 Nově spuštěné

| Sada | Výsledek |
| --- | --- |
| Datová sada Archivistu | **218 PASS, 0 FAIL, 0 SKIP** (dříve 210) |
| UI sada Archivistu se snímky | **75 PASS, 0 FAIL** |
| Objemová měření 3 000 a 10 000 záznamů | **PASS** po opravě, s výhradou v [kapitole 5.2](#52-galerie-editor-a-hromadné-úpravy) |
| Mutace oprav RV-01 až RV-04 | 19 z 20 zachycených jednotlivě, zbývající až spolu s druhou ochranou ([AR-07B, 10.2](ARCHIVIST_AR07B.md#102-mutační-ověření)) |
| Cesta Archivistu přes Backup V2 (`--archivist-backup`) | **2 PASS, 0 FAIL** |
| Publikovaný kandidát | **PASS, 4 starty, všechny návratové kódy 0** |

### 8.2 Převzaté z commitu `44f83d8`

| Sada | Výsledek | Proč platí |
| --- | --- | --- |
| `RadimHub.Backup.Tests` | 34 PASS | Backup V2 se od té doby nezměnil |
| `RadimHub.Restore.Tests` | 51 PASS | totéž |
| `RadimHub.Backup.Compatibility.Tests` | PASS | totéž |
| Obecná sada Shellu | 81 PASS | V Shellu se změnil jen podmíněný kód izolovaného kandidáta |

### 8.3 Neprovedené

| Zkouška | Stav |
| --- | --- |
| Skutečný NAS | **NOT RUN**, schválená výjimka. Síťová cesta je ověřená jen přes místní sdílení téhož počítače |
| Fyzický tisk a měření | **NOT RUN**, schválená výjimka |
| Ostrá migrace | **NOT RUN**, neschválená |
| `--backup-v2-lab boundary` | **NOT RUN**, starší známé selhání mimo Archivist ([AR-07A, kapitola 13.5](ARCHIVIST_AR07A.md)) |

## 9. Izolovaný kandidát

Kapitola popisuje kandidáta z commitu `fd11bc7`. Nahradil ho kandidát v [kapitole 12](#12-ar-09-review-fix), zdejší příkaz proto platí jen pro tento commit.

`artifacts/ar08/candidate/` je Release win-x64 nad syntetickými daty.

| Spouštěč v `artifacts/ar08/` | Profil |
| --- | --- |
| `run-candidate.cmd` | `data`, hlavní |
| `run-candidate-obnova.cmd` | `data-obnova`, pro ověření obnovy |

Na skutečném EXE prošlo se 130 syntetickými záznamy: záloha v obou režimech, nalezené poškození v kopii úložiště, neúplná záloha, společná obnova do druhého profilu, restart a opětovné otevření obou profilů. Otisk katalogů byl ve všech čtyřech startech shodný a ukončení čisté. Bez proměnné `RADIMHUB_AR08_ROOT` i s cizí cestou skončí EXE kódem 64 a nic nezapíše.

SHA-256 souboru `RadimHub.Shell.exe`: `6aad91a50c12d1bd95c715a628879e089f371dcc243992623057a6b034390705`.

Git kandidáta, data ani snímky nepřenáší. Na jiném počítači je potřeba nové sestavení:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar08/candidate
```

## 10. Integrace s `main`

Stav 20. 12. 2026: `origin/main` je `4e157e9` (Singularity 1.0.0, Mastermind 0.5.0 a nové obrázky obou modulů), společný předek `cb4ef95`. Sloučení se zkusilo jen nanečisto, nic se nesloučilo. Konfliktů je **deset** a ve všech platí „ponechat obojí“.

| Soubor | Doporučené řešení |
| --- | --- |
| `docs/INDEX.md`, `docs/ROADMAP.md` | Řádky Mastermind a Singularity z `main`, řádek Archivist z větve |
| `HubComponents.cs` | Oba poskytovatelé dat. Archivist do povinných komponent, Singularity zůstane volitelná |
| `ShellComposition.cs` | Oba moduly v hostiteli, oba záznamy o zmrazení při obnově, dotaz před zavřením u obou |
| `Program.cs`, `RadimHub.Shell.csproj` | Všechny bloky izolovaných kandidátů vedle sebe, oba odkazy na projekty, verze Shellu z `main` |
| `ModuleIdentity.cs`, `ModuleVisualProfile.cs` | Do výčtů nejdřív `Singularity`, potom `Postcard`. Barvy Mastermindu z `main`, přidat Archivist |
| `ArtworkPalette.cs` | Palety obou motivů, nové `Glow` z `main` |
| `tests/RadimHub.Tests/Program.cs` | Přepínače `--archivist` i `--singularity` |

**Co konflikt neukáže a AR-09 to musí ověřit:**

- Testy Shellu s přesnými seznamy modulů a komponent (`ShellCompositionTests`, `SettingsModernizationTests`, `MemoirHomeTests`) je potřeba doplnit o Archivist i Singularity.
- Automaticky sloučené soubory `RadimHub.slnx`, `PlannedModules.cs`, `ModuleIllustration.cs` a `ModuleArtworkDrawing.cs` se musí zkontrolovat očima.
- Archivist a Singularity mají podobnou červenooranžovou barvu. Rozhodne pohled na Domů.
- Při čtení `main` vyšlo najevo, že stránka zálohy nezná název Singularity a jeden test tam čeká šest povinných komponent místo sedmi. Nespouštěl se. Je to věc `main`, ne této větve.

Po sloučení se musí zopakovat obecná sada Shellu, testy Backup V2, sady Archivistu a cílené testy Singularity.

## 11. Rizika a otevřená rozhodnutí

| Riziko | Dopad |
| --- | --- |
| Skutečný NAS nevyzkoušený | Zálohu médií na NAS brát do zkoušky jen jako druhou kopii |
| Tisk nepřeměřený | Před tiskem na etikety vytisknout a změřit zkušební stranu |
| Skutečná sbírka nepřevedená | Do ostrého převodu zůstává hlavní aplikací 1.7.0 |
| Sloučení s `main` | Deset konfliktů a testy se seznamy modulů |
| Rozbalovací seznamy | Sdílený `FluentComboBox` při vytvoření zdržuje okno asi o 6 ms. Oprava by se dotkla všech modulů, je jen zaznamenaná |

| Rozhodnutí uživatele | Doporučení |
| --- | --- |
| **P-47** Export pro 1.7.0 přímo v aplikaci | Doplnit do nabídky před vydáním, kód už existuje. Do té doby stačí příkazová řádka |
| **P-48** Export výběru jako holý seznam | Vyřadit nebo odložit |
| **R1** Katalog zůstane v JSON | Potvrdit. Měření do 10 000 záznamů ho podporují |
| **R2** Originály ve vlastní složce uživatele | Potvrdit, tak je to implementované |
| **R5** Uzavřít analýzu skutečného exportu | Uzavřít. 23 nevyřešených obrázků opravit nebo přijmout před převodem |

## 12. AR-09-REVIEW-FIX

Schválené zadání, příčiny a opravy jsou v [AR-07B, kapitola 11](ARCHIVIST_AR07B.md#11-ar-09-review-fix). Zbytek AR-08 se nezměnil.

| Sada | Výsledek |
| --- | --- |
| Datová sada Archivistu | **226 PASS, 0 FAIL, 0 SKIP**, z toho 8 nových |
| UI sada Archivistu se snímky | **76 PASS, 0 FAIL**, z toho 1 nový |
| Cesta Archivistu přes Backup V2 (`--archivist-backup`) | **2 PASS, 0 FAIL** |
| Publikovaný kandidát | **PASS, 4 starty, všechny návratové kódy 0**, ochrana profilu třikrát kód 64 |
| Mutace | 18 z 18 zachycených |

**Rozsah:** změnila se jen záloha a obnova médií v Archivistu a její texty, proto běžely obě celé sady Archivistu a jeho cesta přes Backup V2. `RadimHub.Backup.Tests` (34), `RadimHub.Restore.Tests` (51), kompatibilita a obecná sada Shellu (81) se přebírají z `44f83d8`, jejich kód se nezměnil. V Shellu se změnily jen cesta a název izolovaného kandidáta.

**NOT RUN:** skutečný NAS, fyzický tisk, ostrá migrace. Starší známé selhání `--backup-v2-lab boundary` se znovu nespouštělo.

**Kandidát:** `artifacts/ar09-review-fix/candidate/`, spouštěče `run-candidate.cmd` a `run-candidate-obnova.cmd` ve složce `artifacts/ar09-review-fix/`. Proměnná profilu je `RADIMHUB_AR09_ROOT`, bez ní nebo s cizí cestou skončí EXE kódem 64. SHA-256 souboru `RadimHub.Shell.exe`: `12670da51a3519e5bcf08b9d9b704599842c3dd9942c9503c9391899cd9b389a`. Na jiném počítači je potřeba nové sestavení:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar09-review-fix/candidate
```

**Autorský verdikt: CONDITIONAL GO** pro nezávislé review. Podmínky ostrého použití zůstávají: skutečný NAS, přeměření tisku a samostatně schválený převod.

## Stav předání

- **Hotovo:** AR-07B-REVIEW-FIX, AR-08A až 08E a AR-09-REVIEW-FIX.
- **Rozpracováno:** nic. Projekt jde sestavit.
- **Neověřeno:** skutečný NAS, fyzický tisk, skutečná sbírka, displej s vyšším měřítkem.
- **Verze:** modul zůstává 0.0.0, vydání schválené nebylo.
- **Další krok:** nezávislé review oprav z [kapitoly 12](#12-ar-09-review-fix), potom rozhodnutí P-47, P-48, R1, R2 a R5. AR-09, sloučení, vydání, `artifacts/current` a ostrá migrace vyžadují samostatný souhlas.
- **Navázalo:** nezávislé review skončilo GO a modul vyšel jako [Heritage 1.0.0](ARCHIVIST_AR09.md).
