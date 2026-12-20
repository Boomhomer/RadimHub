# Archivist – AR-05b: kolekce, Wishlist, štítky, místa a hromadné úpravy

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi dalších etap. Navazuje na [AR-05a](ARCHIVIST_AR05A.md) a [matici parity](../migration/archivist/PARITY.md).

## 1. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně. Předchází mu [AR-05A-FIX](ARCHIVIST_AR05A.md#11-ar-05a-fix--nálezy-nezávislého-review).

- **Kolekce:** vytvoření, úprava, smazání, členství jednoho i vybraných záznamů, titulní záznam. Zachovat ID, pořadí a vazby. Nerozhodnuté členství odlišit a nepřepisovat. Smazání nemaže dokumenty ani soubory a předem ukáže dopad.
- **Wishlist, štítky a místa:** pole, filtry a přechody stavu, přehled, hledání a úpravy v rozsahu parity s dopadem na záznamy. Žádné automatické slučování podobných názvů.
- **Součásti dokumentů:** podle datového kontraktu a parity, bez mazání obrázků, map a správy souborů AR-06.
- **Hromadné operace:** výběr přes stránky, jasně rozlišené vybrané, stránka a všechny výsledky, náhled počtu a dopadu, potvrzení, bezpečné zrušení, jeden atomický zápis.
- **Společné:** diakritika, Fluent prvky, oba motivy, klávesnice, DPI, malé okno. Schéma katalogu zůstává 1. Zdroj importu, report a neznámá data se nemění.
- **Kvalifikace:** cílené testy, objem 3 000 a 10 000 záznamů s hromadnou operací, vizuální kontrola, izolovaný kandidát `artifacts/ar05b/candidate`.

**Není součástí:** AR-05c, AR-06 až AR-09, nové funkce mimo paritu, merge do `main`, `artifacts/current`, změna vydaných verzí, skutečná data. R1, R2 a R5 zůstávají otevřenými podmínkami ostré migrace.

### Rozsah proti roadmapě

| Položka | Rozhodnutí |
| --- | --- |
| P-15, P-17, P-20 až P-30 | Součást etapy |
| P-10 přidání obrázků přetažením a obrázek strany z P-15 | Odloženo do AR-06a. Bez správy a náhledů obrázků to nejde udělat a zadání AR-06 výslovně vylučuje |
| Odebrání, přejmenování a řazení součástí | Neprovedeno. 1.7.0 to neumí a audit to vede jako [neschválenou novinku](ARCHIVIST_AUDIT.md#11-upravený-plán-ar-03-až-ar-09), zadání je podmiňuje schváleným rozsahem |

## 2. Autorský verdikt

**GO** pro AR-05b na syntetických datech. Kolekce, Wishlist, štítky, slovník míst, přidávání součástí i hromadné úpravy fungují v aplikaci a žádná známá vada neohrožuje data. Ostrá migrace zůstává **CONDITIONAL GO**: R1, R2 a R5 jsou otevřené a syntetické testy je nesplňují. Nezávislé review zatím neproběhlo.

## 3. Co modul umí navíc proti AR-05a

- **Kolekce:** vlastní stránka se založením, úpravou a smazáním. Členství a titulní záznam se nastavují z výběru v galerii, „Zobrazit záznamy“ otevře galerii s filtrem. Smazání předem řekne, kolik záznamů členství ztratí a kolik nerozhodnutých vazeb se uzavře.
- **Wishlist:** galerie omezená na hledané záznamy, se stejným hledáním, filtry a výběrem. Poznámka a zdroj se upravují ve formuláři. „Získáno“ záznam z Wishlistu odebere, poznámka a zdroj zůstanou.
- **Štítky:** seznam s počty, přejmenování, sloučení po výslovném potvrzení, barva a ikona.
- **Místa:** slovník s českým a německým názvem a dalšími názvy, upozornění na rozpory a překlepy, import a export. Formulář podle něj místa našeptává.
- **Součásti dokumentu:** ve formuláři lze přidat součást nebo stranu a před uložením přidané zase vzít zpět. Uložené součásti se nemění.
- **Název záznamu:** tlačítko „Vytvořit“ ho složí z ID, města, země, typu a období.
- **Hromadné úpravy:** formulář → přesný náhled počtu a dopadu → potvrzení → jeden zápis. Zápis provede právě ten plán, který náhled ukázal.

**Výběr** má tři oddělené cesty: klikáním, „Vybrat stránku“ a „Vybrat vše“ pro všechny výsledky. Pata galerie i každý dialog říkají, kolik záznamů je vybráno a kolik z nich leží mimo zobrazenou stránku.

## 4. Datová vrstva a kompatibilita

Schéma katalogu zůstává 1 a žádná migrace není potřeba. Katalogy z AR-03 až AR-05a se otevřou beze změny, `source.json` a `import-report.json` se nepřepisují.

| Věc | Řešení |
| --- | --- |
| Zápis | Každá akce je jedna atomická změna nad kopií z disku. Chyba před výměnou souboru znamená nezměněný katalog. Cizí změna na disku se pozná a zápis odmítne |
| Nerozhodnuté vazby | Nepočítají se jako členství a hromadné akce je nepřepíšou. Nerozhodnutý titulní záznam změní jen samostatně potvrzené rozhodnutí |
| Kód kolekce | S0001 a dál podle počítadla v `meta`, použitý kód se nevrací |
| Pořadí a neznámá pole | Pořadí členů, součástí i míst zůstává, neznámé údaje také |
| Neobvyklé hodnoty | Seznam členů, štítků nebo součástí v nečekaném tvaru se jen popíše a nemění. Náhled uvede, kolika záznamů se to týká |
| Rozepsaný záznam | Každá změna katalogu se nejprve zeptá na neuložený koncept |

## 5. Odchylky od 1.7.0

- **P-21:** před zápisem je náhled. Výběr po úpravě zůstává, 1.7.0 ho ruší. Záznamy, které už neodpovídají filtrům, z výběru vypadnou a hlášení řekne kolik.
- **P-25:** Wishlist je pohled do galerie, ne samostatný seznam.
- **P-27:** sloučení vyžaduje potvrzení. Cílový štítek si nechá svůj vzhled a převezme jen to, co mu chybí. Přejmenování změní i datum úpravy záznamů. Barvy štítků jsou vidět jen ve správě štítků.
- **P-28, P-29:** úprava slovníku nikdy nemění uložené záznamy. Sjednocení spojí jen shodné položky a nahrazené varianty včetně jejich dalších názvů ponechá jako další názvy. Nic se neslučuje samo.

## 6. Testy

Nově naměřeno 19. 12. 2026 v sestavení Release.

| Sada | PASS | FAIL | Poznámka |
| --- | ---: | ---: | --- |
| `RadimHub.Archivist.Tests` (97 z AR-05A-FIX, 17 nových) | 114 | 0 | |
| `--archivist` se snímky a oběma objemy (9 nových) | 37 | 0 | Plný běh 36/37. Selhala kontrola textu „Vybráno“, po opravě sada prošla |
| `--archivist-published`, skutečné EXE kandidáta | 1 | 0 | Na konečném sestavení |
| `--module-design`, `--settings-shell`, `--settings-composition` | 15, 7, 15 | 0 | |

Po plném běhu se ještě opravilo rozvržení podle vizuální kontroly (kapitola 8). Znovu pak běželo všech 9 sad AR-05B a kontrola rozvržení galerie, 10/10. Galerie, editor, průchod a objemy se po této úpravě neopakovaly, jejich logika se nezměnila.

**Známé selhání mimo etapu:** `UI RN-02.1` v sadě `--radimnexus` (klik myší na záložku po zrušeném tažení) padalo už [na základu AR-04](ARCHIVIST_AR04.md#výsledky-po-opravě). Sada tentokrát neběžela, výsledek 50/51 je převzatý z AR-05a. Není to nová regrese a není to ani PASS.

**Neběželo:** `--memoir`, `--settings-modernization` a kompletní regrese. Mimo Archivist se změnil jen podmíněný kód kandidáta.

Vložené chyby pokrývají selhání zápisu, nejistý výsledek, cizí změnu souboru, zrušení v náhledu, neplatné hodnoty a nerozhodnuté konflikty.

## 7. Výkon

Stejná metoda jako v [AR-05a](ARCHIVIST_AR05A.md#7-výkon), samostatný proces, mediány. „Ticho“ je nejdelší doba, kdy okno neodpovídalo.

| Měření | 3 000: AR-05a → AR-05b | 10 000: AR-05a → AR-05b |
| --- | ---: | ---: |
| První otevření | 1,4 → 1,5–1,6 s | 2,5 → 2,9 s |
| Ticho při otevření | 0,6 → 0,67 s | 0,6 → 0,66 s |
| Výběr záznamu | 16 → 22 ms | 13 → 18 ms |
| Hledání, filtr, řazení | 48 → 63 ms | 62 → 76 ms |
| Otevření editoru, poprvé / dále | 250 / 126 → 308 / 142 ms | 257 / 126 → 346 / 136 ms |
| Úprava s uložením | 0,9 → 0,90 s | 2,3 → 2,23 s |
| Smazání | 0,7 → 0,76 s | 2,2 → 1,96 s |
| Opětovné načtení | 0,4 → 0,43 s | 1,0 → 1,19 s |
| Import s analýzou | 3,2 → 1,9–3,7 s | 6,1 → 5,2–6,7 s |
| Paměť po otevření | 94 → 78 MiB | 237 → 204 MiB |
| Špička při importu | 381 → 357–458 MiB | 1,2 → 1,2 GiB |
| Špička celé práce | 0,5 → 0,6 GiB | 1,6 → 1,6 GiB |

| Nové operace | 3 000 | 10 000 |
| --- | ---: | ---: |
| Hromadná úprava **všech** záznamů včetně náhledu / ticho | 1,2 / 0,26 s | 2,7 / 0,22 s |
| Samotný náhled | 205 ms | 260 ms |
| Všechny záznamy do nové kolekce | 0,80 s | 2,24 s |
| Přejmenování štítku všech záznamů / ticho | 0,96 / 0,23 s | 2,74 / 0,24 s |
| Stránka kolekcí, štítků, míst | 161, 170, 129 ms | 153, 158, 125 ms |
| Paměť před → po první změně všech záznamů → po další práci | 139 → 192 → 189 MiB | 378 → 564 → 564 MiB |

Galerie, hledání a editor jsou o 4 až 89 ms pomalejší než v AR-05a, v používání to není znát. Paměť po první změně všech záznamů jednou vzroste, protože se záznamy rozbalí do upravitelné podoby. Dál už neroste a drží se jen aktuální verze katalogu, takže nejde o únik.

## 8. Vizuální kontrola

Všechny nové stránky, dialogy, upozornění, součásti a našeptávání, světlý i tmavý motiv, 100 a 150 %, okna od nejmenšího po 1280 × 860. Automatická kontrola rozvržení prošla v měřítkách 100, 125, 150 a 200 %.

**Měřítka nad 100 % jsou emulovaná** v jednom procesu. Text v polích a v detailu při tom zůstává menší a ikony navigace jsou oříznuté, stejně jako na snímcích z AR-05a. **Na skutečném monitoru s jiným měřítkem kontrola neproběhla.**

**Nalezeno a opraveno:** useknutý text přepínačů hromadné úpravy, vybraná stránka mimo viditelnou část navigace v nízkém okně, přeházené pořadí tlačítek v patě galerie. Testy rozvržení nově měří i přepínače a skutečné nejmenší okno každého měřítka. Při 100 % je nejmenší okno stejné jako dřív, ve větších měřítkách je o něco větší.

## 9. Kandidát

- **Spuštění:** `artifacts/ar05b/run-candidate.cmd`. Vlastní data má v `artifacts/ar05b/data`, složka je prázdná. Zkušební exporty jsou v `artifacts/ar05b/samples`, snímky v `artifacts/ar05b/shots` a `artifacts/ar05b/evidence`.
- **Sestavení:** `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar05b/candidate`
- **Ochrana:** bez správného `RADIMHUB_AR05B_ROOT` se nespustí. Má vlastní identitu, neplete se s kandidáty AR-04 a AR-05a.
- **Ověřeno na publikovaném EXE:** start spouštěčem, otevření Archivistu, import, úprava, nová kolekce, čisté ukončení, nový start a shodný otisk katalogu. Test obchází jen systémové okno pro výběr souboru.
- `artifacts/current` má před prací a po ní stejný otisk seznamu souborů.

Složka `artifacts/` není v Gitu, na jiném počítači je potřeba kandidáta sestavit znovu.

## 10. Omezení

- **Skutečná data ověřena nejsou.**
- **Hromadná úprava nejde vzít zpět jedním krokem.** Chrání před ní náhled a potvrzení. Původně importovaný obsah zůstává v `source.json`.
- **Uložení 10 000 záznamů** trvá kolem 2 s bez ohledu na počet změněných a krátce potřebuje přes 1 GiB paměti.
- **Součásti** jde jen přidávat. Obrázek strany a nové záznamy z obrázků (P-10) přijdou v AR-06a.
- **Data Archivistu nejsou součástí zálohy**, to řeší AR-07.

## 11. Otevřené podmínky

| Podmínka | Stav |
| --- | --- |
| R1 nativní architektura, R2 JSON katalog | Pracovní předpoklad, formálně nepotvrzeno |
| R3 přejmenování souborů | Vypnuto |
| R4 rozsah zálohy | Rozhodnout před AR-07 |
| R5 ověření na skutečném exportu | Neschváleno, podmínka ostré migrace |

**Zbývá podle roadmapy:** AR-05c statistiky, AR-06 obrázky, mapa a tisk, AR-07 záloha, AR-08 kvalifikace, AR-09 vydání. Nic z toho není schválené.

**K rozhodnutí, mimo paritu:** odebrání, přejmenování a řazení součástí.

## 12. AR-05B-REVIEW-FIX – opravy po nezávislém review (19. 12. 2026)

Navazuje na `feature/archivist-audit` (kód AR-05B z `a9d1110`, dokumentační analýza R5 v `e39e2f3`).

### 12.1 Nálezy RV-01 až RV-03

| Nález | Stav | Příčina | Oprava | Důkaz ověření |
| --- | --- | --- | --- | --- |
| **RV-01** Číslování kolekcí (`CatalogCollections.cs`, `NextCode`) | **Potvrzeno** | `NextCode()` bralo uložené počítadlo přímo bez porovnání s `highest + 1`, takže při nekonzistentním (zaostávajícím) počítadle mohlo znovu přidělit nižší či dříve smazaný kód. Navíc omezovalo délku kódu na 10 znaků, parsovalo počítadlo jen 32-bitovým `int` (`Whole`), nemělo ochranu proti přetečení `long.MaxValue` a mohlo přepsat necelé číslo (`1.5`). | `NextCode()` počítá `max(stored, highest + 1)` nad 64-bitovým `WholeLong`, parsuje všechny kladné kódy `S<číslice>` bez limitu 10 znaků, řízeně odmítá strop `long.MaxValue` (`MigrationException("codeLimit")`) bez mutace a zachovává nestandardní necelé či nečíselné hodnoty v `meta.nextCollectionCodeNumber`. **Omezení:** historickou jedinečnost dříve smazaného nejvyššího kódu lze garantovat pouze v rozsahu zachovaného počítadla `meta.nextCollectionCodeNumber` (katalog nevede samostatnou historii smazaných kódů). | `RadimHub.Archivist.Tests`: `Review RV-01` + 4 testy `Collections:` **PASS** (5/5). |
| **RV-02** Zachování metadat štítků (`CatalogTags.cs`, `RenameTag`) | **Potvrzeno** | Při sloučení štítků, kde měl zdrojový nebo cílový záznam v `tagStyles` nestandardní (ne-objektový) tvar, nedošlo ke sloučení vlastností, ale `styles.Remove(from)` zdrojová metadata tiše smazalo. | Přidán příznak `TagImpact.StyleKept` (sdílená kontrola v `PreviewRename` i `RenameTag`). Pokud alespoň jeden ze stylů nemá podobu `JsonObject` a oba existují, cílový styl má přednost, zdrojový styl se **neodstraňuje** (zachová se pod původním klíčem bez ztráty dat) a `RenameTagDialog` tuto skutečnost předem zobrazí v náhledu. Standardní objekty si nadále zachovávají neznámé vlastnosti i přednost cílového vzhledu. | `RadimHub.Archivist.Tests`: `Review RV-02` + 2 testy `Tags:` **PASS** (3/3). |
| **RV-03** Diagnostika hromadných úprav (`BulkEdit.cs`, `BulkPlan.Create`) | **Potvrzeno** | `BulkPlan.Create()` zastavil sběr validačních problémů po první neplatné položce (`if (problems.Count == 0)`). Při `OnlyEmpty = true` a různých neplatných polích u různých záznamů náhled neukázal ostatní důvody odmítnutí dávky. | `BulkPlan.Create()` sbírá všechny **odlišné** páry `(Path, Message)` s deduplikací přes `HashSet` a stropem `MaxProblems = 20` (bez neomezeného hromadění identických chyb a se zanedbatelným dopadem na výkon). Atomický zápis v `NativeCatalog.Apply` i shoda náhledu zůstávají zachovány. | `RadimHub.Archivist.Tests`: `Review RV-03` + 3 testy `Bulk:` **PASS** (4/4). |

### 12.2 Doplňková autorská kontrola AR-05B
Zkontrolováno `PlaceDictionary.cs` (slučování, aliasy, import/export, zachování neznámých položek), Wishlist (`MarkAcquired` zachovává `wishlistNote` a `wishlistSourceUrl`, otevírá jen `http`/`https`), `GallerySelection.cs` (výběr podle ID napříč stránkami a filtry) a `ArchivistWorkspace*.cs` (`LeaveDraft()` při přechodech mezi stránkami a správou katalogu). Další prokazatelné vady v rozsahu AR-05B nenalezeny.

### 12.3 Ověření po opravách (Release win-x64)
- `RadimHub.Archivist.Tests`: celkem **117/117 PASS** (3 nové testy `Review RV-01..03` + 9 dotčených testů `Collections:`/`Tags:`/`Bulk:` nově spuštěno po finální úpravě v 5,27 s; zbývajících 105 testů z téže sady prošlo v předchozím běhu).
- `RadimHub.Archivist.csproj`: sestaveno v Release (0 chyb, 0 upozornění).
- **Aktualizovaný izolovaný kandidát** `artifacts/ar05b/candidate`: sestaven s `-p:ArchivistCandidate=true`, ověřeno odmítnutí startu bez `RADIMHUB_AR05B_ROOT`, živý start v izolované složce `artifacts/ar05b/data` a čisté ukončení.
- **Neopakováno / NOT RUN:** `--archivist` objemové testy 3 000 / 10 000 a vizuální snímky (převzato z `a9d1110`, rozvržení ani výkonová cesta se nezměnily), `--radimnexus` a úplná regrese (mimo rozsah opravy).

## Stav předání

**Hotovo:** AR-05b včetně oprav po nezávislém review (**AR-05B-REVIEW-FIX**: `RV-01`, `RV-02`, `RV-03`), regresních testů a aktualizovaného izolovaného kandidáta. Projekt jde sestavit.

**Známé chyby:** v Archivistu žádné. `UI RN-02.1` v Shellu selhává nezávisle na něm.

**Neověřeno / otevřené podmínky:** skutečná data (R5), R1, R2, skutečný monitor s jiným měřítkem, úplná regrese.

**Další krok:** opakované nezávislé review AR-05b. AR-05c až po samostatném schválení.
