# Heritage – prezentační detail pohlednice

**Schválený vizuální návrh · 21. 12. 2026 · realizováno, vydáno v Heritage 1.2.0 (21. 12. 2026)**

Uživatel návrh schválil 21. 12. 2026 beze změn („prezentace v detailu pohlednice je dobrý nápad, všechno se mi líbí“), včetně náhledů součástí pod snímky a zvýrazněných kolekcí pod hlavičkou. Dokument je podklad pro realizaci. Není zadáním etapy, změnou verzí ani souhlasem s implementací; ty se schvalují samostatně podle AGENTS.md.

- Pracovní plátno: [Heritage – detail pohlednice](https://claude.ai/artifact/7es6urtpHCZgfprcAYYz1X) (soukromý artefakt uživatele).
- Makety v repozitáři: [`evidence/heritage-detail/`](evidence/heritage-detail/). Všechny jsou návrhy, ne snímky implementace. Ilustrace pohlednic jsou kreslené zástupné obrázky.

## 1. Proč

Detail záznamu (`RecordProfile`) je po HER-12 jeden svislý list: hero hlavička, snímky a pod nimi `FactSheet` se sekcemi z `CatalogText.Item`. Snímky a údaje soupeří o stejný sloupec, pohlednice nepůsobí jako hlavní obsah a uživatel detail hodnotí jako nevzhledný (otevřený bod 1.2.0). Návrh mění detail na **prezentaci**: pohlednice vlevo jako fyzický předmět, údaje vpravo jako přehledný popis.

## 2. Makety

| Světlý motiv 1280 × 860 | Tmavý motiv 1280 × 860 |
| --- | --- |
| ![Detail – světlý](evidence/heritage-detail/heritage-detail-light.png) | ![Detail – tmavý](evidence/heritage-detail/heritage-detail-dark.png) |

| Malé okno 840 × 600 | Stavy obrazové plochy |
| --- | --- |
| ![Detail – malé okno](evidence/heritage-detail/heritage-detail-small.png) | ![Stavy obrazové plochy](evidence/heritage-detail/heritage-detail-states.png) |

## 3. Rozložení

### Lišta záznamu (výška 60 px)

- Vlevo „‹ Katalog“ (návrat se zachovaným filtrem, řazením, výběrem, stránkou a posuvem) a drobečková navigace s popisem aktivního filtru a ID.
- Vpravo listování v rámci aktuálního výběru galerie („12 z 38“, ‹ ›), dále **Na mapě**, **Tisk**, hlavní akce **Upravit** (akcentová výplň) a menu **•••** se Smazat… a Poloha….
- Pod 1000 px šířky modulu se Na mapě a Tisk přesouvají do •••.

### Obrazová plocha (vlevo, 736 px při 1280 × 860)

- Tlumené pozadí (`#E9EDF5` světlý, `#070C17` tmavý), snímky jako fyzické karty: zachovaný poměr stran, bez ořezu, tenký okraj a stín.
- Přepínač **Líc a rub / Jen líc / Jen rub**. Pohlednice na šířku: líc nad rubem; na výšku: vedle sebe. Při „Jen líc/rub“ dostane strana celou plochu.
- Štítek strany (Líc/Rub) v levém horním rohu, tlačítko zvětšení vpravo nahoře; klik na snímek otevře existující `ImageViewerForm`.
- Dole řádek **Součásti**: náhled „Líc a rub“ a dalších součástí (obálka, strany). Vybraná součást má akcentový rámeček.
- Informativní řádek vpravo nahoře (orientace, případně rozměr, jen pokud je v datech; nic se nevymýšlí).

### Panel údajů (vpravo, zbytek šířky, jeden svislý posuvník)

Pořadí shora:

1. **Hlavička:** štítek typu (např. POHLEDNICE), ID (neproporcionální písmo), název 26 px tučně, řádek místa (město tučně · německý název · země s kódem ISO-2) a období, stylované štítky (`TagPaint`).
2. **Kolekce:** zvýrazněný blok s odkazy na kolekce (titulní snímek, název, počet). Klik otevře detail kolekce.
3. **Pošta:** čtyři dlaždice Odesláno (datum), Známka, Razítko, Popsáno. Hodnota „Ano/Ne“ nebo údaj, chybějící údaj jako „neuvedeno“, nikdy jako nula nebo Ne.
4. **Lokalita:** malá mapka s bodem a výsečí směru pohledu, vedle Popis, Souřadnice, Pohled (směr a záběr), Přesnost; odkaz „Otevřít na mapě“. Bez souřadnic se mapka nezobrazuje.
5. **Korespondence:** Odesílatel, Příjemce, Text (kurzívou, zkrácený, celý po rozbalení).
6. **Poznámky.**
7. **Patička:** Vytvořeno · Změněno · odkaz **Všechna pole záznamu** (zbytek dnešního `FactSheet`: Údaje dokumentu, Součásti, Obrázky, Další zachovaná pole, původ ID). Žádný údaj nesmí zmizet.

Sekce bez dat se nezobrazují.

## 4. Stavy obrazové plochy

| Stav | Chování |
| --- | --- |
| Jen líc (rub chybí) | Líc ve větší velikosti, vedle úzká přerušovaná výzva „Rub nenaskenován · Přidat v editoru“. Rub nezabírá polovinu plochy. |
| Dokument bez snímku | Prázdný stav s ikonou dokumentu, větou „Všechny údaje záznamu jsou vpravo“ a tlačítkem „Upravit a přidat snímek“. |
| Hledám (WANTED) | Páska WANTED v rohu plochy, štítek HLEDÁM v hlavičce, v panelu Zdroj a Poznámka k hledání; hlavní akce **Získáno…** (existující akce získání) místo Upravit. WANTED zůstává anglicky záměrně. |
| Vícedílný dokument | Jedna strana ve velikosti, šipky ‹ › a klávesy ←/→, náhledy stran a obálky v řádku Součásti, štítek „Strana 2 z 4“. |
| Chybějící soubor | Rám se zástupnou plochou a stavem z `RecordImageStrip.StatusText`, odkaz na diagnostiku médií. |

## 5. Malé okno (840 × 600)

Lišta zkrácená na ‹, ID, listování, Upravit a •••. Obrazová plocha nahoře (snímky vedle sebe), panel údajů pod ní, celé v **jednom** svislém posuvníku. Žádné vodorovné posouvání.

## 6. Vizuální tokeny

Ze stávajícího kódu, nic nového:

- `ControlTokens` světlý/tmavý (Canvas, Surface, Raised, Border, Text, Muted); akcent Heritage z `ModuleIdentity.For("Archivist")` (světlý `#B0452A`, tmavý `#E9795D`, ink `#8F3520` / `#FFC2AE`).
- Písmo Segoe UI (makety používají Inter jako náhradu), nadpis záznamu 26 px tučně, nadpisy sekcí 12 px tučně verzálkami s prostrkáním, text 13 px.
- Tlačítka `FluentButton` 34 px, hlavní akce `Primary`.
- Barvy dlaždic Pošty: zelená ikona jen pro „Ano“, šedá pro „Ne/neuvedeno“; kontrast textu min. 4,5 : 1.

## 7. Návrh realizace (ke schválení)

- Přestavět `RecordProfile` na dvousloupcové rozložení: nový vnitřní panel obrazové plochy (snímky, přepínač, součásti) a panel údajů. Využít existující: `RecordImageStrip.ExtractSlots`, asynchronní načítání se zrušením a generací (`_pending`, `_generation`), `ImageViewerForm`, `TagPaint`, `CatalogText`, `FactSheet` pro „Všechna pole záznamu“ a pro čtečku obrazovky / Ctrl+C.
- Dlaždice Pošty, blok Kolekcí a Lokality jako nové malé ovládací prvky uvnitř modulu; mapka z existující cache dlaždic mapy, bez síťového požadavku při vykreslení.
- Lišta záznamu: využít existující `_back`, `_earlier`, `_later`, `_more`, `_edit`.
- Bez změny dat, katalogu JSON, R3/R4, Backup V2 a ostatních modulů. Bez nových datových polí.

## 8. Ověření (návrh)

- Cílené testy rozložení: 1280 × 860 a 840 × 600, světlý/tmavý, DPI 100/125/150/200 %, high contrast.
- Syntetické záznamy: pohlednice na šířku i na výšku, jen líc, bez snímku, Hledám, vícedílný dopis, chybějící soubor, dlouhý název, mnoho štítků, záznam bez lokality a pošty.
- Funkčně: návrat do galerie se zachovaným kontextem, listování, zvětšení, přepínač stran, součásti, „Všechna pole záznamu“, klávesnice a čtečka obrazovky.
- Výkon: otevření detailu nesmí zhoršit dnešní měření profilu z HER-12 o více než 10 %.

## 9. Zadání realizace (schváleno 21. 12. 2026)

Uživatel schválil realizaci tohoto návrhu jako otevřený bod 4 před vydáním Heritage 1.2.0 ([plán 1.2](HERITAGE_1_2_0_PLAN.md#sloučení-do-main-21-12-2026)).

- **Výsledek:** použitelný detail v aplikaci podle maket v § 2, ne prototyp. Ilustrace v maketách jsou zástupné; detail ukazuje skutečné snímky záznamu.
- **Rozsah (§ 3–6):**
  - lišta záznamu (‹ Katalog se zachovaným kontextem galerie, popis filtru a ID, „N z M“, Na mapě, Tisk, Upravit, ••• se Smazat… a Poloha…; pod 1000 px Na mapě a Tisk do •••);
  - obrazová plocha (fyzické karty, přepínač stran, rozložení podle orientace, štítek strany, zvětšení v `ImageViewerForm`, řádek Součásti);
  - panel údajů s jedním posuvníkem: hlavička, Kolekce, Pošta, Lokalita s mapkou jen z cache dlaždic, Korespondence, Poznámky, patička „Všechna pole záznamu“; sekce bez dat se nezobrazují, chybějící údaj je „neuvedeno“;
  - stavy: jen líc, bez snímku, Hledám, vícedílný dokument, chybějící soubor;
  - malé okno 840 × 600.
- **Hranice:**
  - žádný údaj nezmizí: co není v sekcích, je ve „Všechna pole záznamu“; čtečka a Ctrl+C dostávají celý text;
  - beze změny dat, JSON, polí, R3/R4, obrazových vazeb, Backup V2 a ostatních modulů; bez nových závislostí a WebView;
  - zachovat asynchronní načítání se zrušením a generací, uvolňování bitmap a vlastnictví obrázků mimo LRU;
  - barvy a rozměry ze stávajících tokenů; nové jen podle tohoto dokumentu; žádné funkce mimo návrh.
- **Testování (uzavřený rozpočet):**
  - syntetická data asi 15 záznamů (na šířku, na výšku, jen líc, bez snímku, Hledám, dopis se 4 stranami a obálkou, chybějící soubor, dlouhý název, 8+ štítků, bez lokality a pošty, ve 2 kolekcích);
  - cílené UI testy: 1280 × 860 a 840 × 600, oba motivy, DPI 100–200 % (emulace), high contrast, návrat s kontextem, listování, přepínač stran, součásti, zvětšení, „Všechna pole“, klávesnice, přístupné názvy;
  - výkon: otevření a přepnutí detailu, 3 000 záznamů, medián 3, nejvýše o 10 % hůř než před změnou;
  - regrese jen dotčených cest Heritage; snímky kandidáta v `artifacts/heritage-detail/`.
- **Git a kandidát:** průběžné commity a push na `feature/heritage-detail` po rozložení a po stavech a malém okně; izolovaný kandidát v `artifacts/heritage-detail/candidate/`. Bez merge, vydání, verzí, changelogu a `artifacts/current`. Odhad 8–12 h.

## 10. Stav předání

- **Výchozí měření výkonu (před změnou, `6f49011`):** HER-12 výkon detailu neměřil, a proto je základem nový harness `HER-DETAIL-perf` na současném detailu (3 000 záznamů, 1280 × 860, 100 %, nový start modulu v každém ze 3 běhů). Dvě opakování: otevření **172,37 / 161,07 ms**, přepnutí na další záznam **172,30 / 170,28 ms** (mediány). Limit +10 % vůči průměru: otevření ≤ 183 ms, přepnutí ≤ 188 ms.
- **Hotovo (bloky 1–5):** lišta záznamu, obrazová plocha, panel údajů, stavy a malé okno podle § 3–6. Kód: `RecordStage.cs` (plocha snímků), `RecordSheet.cs` (panel údajů), `ArchivistWorkspace.Detail.cs` (lišta a •••), přestavěný `RecordProfile.cs`; `FactSheet` umí skrýt pole zobrazená v sekcích; `IMapTileCache` čte dlaždice jen z disku; `MapView.ShowRecord` pro „Na mapě“.
- **Zachované kontrakty:** data, JSON, pole, R3/R4, obrazové vazby, Backup V2 a ostatní moduly beze změny; bez nových závislostí. Načítání snímků asynchronní se zrušením a generací, bitmapy detailu se uvolňují při změně záznamu/strany, náhledy kolekcí jdou přes LRU `ThumbnailManager`. Návrat z detailu se vrací na záznam, ze kterého byl otevřen (beze změny proti 1.2), i po listování.
- **Opraveno během ověření:** výška lišty (TableLayoutPanel bral výchozích 100 px), oříznutý řádek místa, text pásky WANTED mimo pásku, lámání popisků v Lokalitě (mapka vedle řádků jen při dost široké sekci), odkazy přesahující sekci o 1–2 px při 125 %, pořadí Tab (snímky před panelem, skupiny bez akce nejsou zastávkou). Výkon: skrytý pás obrázků se na okamžik zobrazoval a detail se přeskládal dvakrát; plocha při každém přeskládání skrývala a znovu ukazovala karty; profil se při otevření skládal třikrát (560 → 629 → 675 px) – nyní jednou před vykreslením.
- **Testy (nově naměřeno, syntetická data, izolovaný profil):**

  | Test | Výsledek |
  |---|---|
  | `HER-DETAIL: every state … fits` – 9 stavů × 1280 × 860 a 840 × 600 × 100/125/150/200 % (emulace DPI) × světlý/tmavý + emulovaný vysoký kontrast | PASS, 180 stavů |
  | `HER-DETAIL: every value …` – každý řádek záznamu je v sekci nebo ve „Všechna pole“, čtečka, Ctrl+C, „neuvedeno“, stavy ploch, mapka bez síťového požadavku | PASS, 476 řádků z 15 záznamů |
  | `HER-DETAIL: back to the gallery …` – návrat (filtr, řazení, výběr, stránka 2 z 650 záznamů, posun), „N z M“, konce, strany, zvětšení, „Všechna pole“, Na mapě, lišta pod 1000 a 700 px, Tab a názvy | PASS |
  | Regrese dotčených cest: HER-UX-03, HER-UX-04, HER-UX-RV-01/02/03, HER-12-A, HER-12-B (vizuál i ISO), AR-05A-04, AR-05B Wishlist (Získáno), AR-06A prohlížeč, AR-06B mapa → detail, AR-06C tisk z detailu | PASS (13) |
  | AR-04B, AR-05A-01, AR-06A pás obrázků | FAIL – shodná zpráva jako dříve existující selhání z 1.1.0 (viz [plán 1.2](HERITAGE_1_2_0_PLAN.md)); kód těchto cest se nemění, AR-06C nyní prochází |
  | `HER-DETAIL-perf` (3 000 záznamů, medián 3, dvě opakování) | PASS: otevření **161,20 / 168,86 ms** (limit 183), přepnutí **123,94 / 135,48 ms** (limit 188) |

  Testy, které hledaly odstraněné prvky starého profilu (`ProfileSide`, `ProfilePages`, `ProfileEyebrow`, `ArchivistSource`, tlačítko Smazat v liště), jsou převedeny na nový detail se stejným ověřovaným chováním; `Her12ReviewProfile` byl nahrazen testy HER-DETAIL.
- **Odchylky od maket:** detail je užší o postranní panel modulu (232 px), proto panel údajů 40 % šířky (při 1280 asi 412 px místo 487) a dlaždice Pošty ve 2 × 2 místo 4 v řadě; „Získáno“ bez trojtečky (existující akce nemá dialog); nadpisy sekcí bez prostrkání; malé okno ponechává řádek Součásti místo souhrnu v horní řádce; mapka bez dlaždic v cache je schematická; náhledy stran dokumentu jsou ve stejných dlaždicích jako ostatní součásti.
- **Omezení ověření:** DPI je emulace (`SystemDpi`), ne skutečné nastavení Windows; vysoký kontrast je emulovaný jen pro nové prvky detailu (`DetailLook.ContrastForTests`), sdílené prvky (lišta, `FluentButton`, `FactSheet`) a pozadí plochy nastavené při změně motivu emulací nepokryty; skutečný režim vysokého kontrastu nespuštěn (NOT RUN).
- **Kandidát (izolovaný, syntetická data):** `artifacts/heritage-detail/candidate/` (spouštěč `run-candidate.cmd`, profil `data/` s 15 syntetickými záznamy z `HerDetailFixture`), sestavený z `8fa71d9` příkazem `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -p:ArchivistCandidateRoot=<repo>\artifacts\heritage-detail\candidate\data -o artifacts/heritage-detail/candidate/candidate`. 537 souborů, SHA-256 v `artifacts/heritage-detail/candidate-sha256.txt`; `RadimHub.Shell.exe` `53815f2e…bc8872a`, `RadimHub.Archivist.dll` `d22dd64b…0bad546`. Git `artifacts/` nepřenáší – na jiném počítači je nutné nové sestavení.
  - `--archivist-published`: PASS (4 starty s kódem 0, odmítnuté starty bez kořene, stejný otisk katalogu).
  - Turn 13 (`HerDetailShots.cs`, snímky přímo z kandidáta): PASS, 24 snímků v `artifacts/heritage-detail/evidence/` – detail, na výšku, jen líc, bez snímku, Hledám, chybějící soubor, dlouhý název, vícedílný (strana 2), „Všechna pole“, 840 × 600 a jeho konec, návrat do galerie; světlý i tmavý motiv.
  - Srovnání s maketami vedle sebe: `artifacts/heritage-detail/porovnani/` (1 detail světlý, 2 tmavý, 3 malé okno, 4 stavy). Snímky UI testů včetně 200 % a emulovaného kontrastu: `artifacts/heritage-detail/ui/`.
- **Verze:** Heritage (modul) si změna žádá MINOR, nese ji ale plánované vydání 1.2.0; Data 1.0.0 (nové rozhraní `IMapTileCache` jen přidává) a Shell 0.15.0 beze změny. V etapě se verze neměnily; vydáno v Heritage 1.2.0 (Heritage 1.2.0, Data 1.1.0), viz [vydání 1.2.0](HERITAGE_1_2_0_PLAN.md#vydání-heritage-120-21-12-2026).
- **NOT RUN:** skutečný režim vysokého kontrastu Windows a skutečné DPI (jen emulace), plná UI sada RadimNexusu (mimo schválený rozsah), nezávislé review (Ruby).
- **Nápady mimo rozsah (neimplementováno):** širší panel údajů nebo užší postranní panel pro 4 dlaždice Pošty v řadě; souhrn součástí v horní řádce malého okna místo řádku Součásti; náhledy stran ve tvaru stránky.
- **Uzavření:** uživatel 21. 12. 2026 rozhodl o vydání bez nezávislého review (Ruby) a o sloučení do `main` v rámci Heritage 1.2.0. `artifacts/current` se aktualizuje jen na žádost uživatele.
