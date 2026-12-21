# Heritage 1.2.0 – plán vydání

Výchozí stav: Heritage 1.1.0 (`main` `15aaba0`). Cíl: dokončení UX modernizace, geografický slovník a výkon editoru. Zachovat plynulost současné aplikace. Jeden opravný balík, jedna vývojová větev (`feature/heritage-1.2`, již existuje), společná kvalifikace a vydání po schválení.

Stav: schválený rozsah po praktickém testování 1.1.0; 11 implementačních bloků. Navigace a běžná práce jsou podle uživatele plynulé. Plán doplněn po nezávislém review commitu `47cae1c` (ověření proti kódu `15aaba0`, viz § Ověřený výchozí stav).

## Ověřený výchozí stav (review `47cae1c`)

Review ověřilo bloky proti kódu `15aaba0`. Několik bloků je menších, než plán předpokládal, nebo jde o novou funkci místo regrese:

| Blok | Zjištění v kódu | Dopad na rozsah |
| --- | --- | --- |
| RV-04B | `BulkPlan.TitleOf` (`BulkEdit.cs`) skládá název podle 1.7.0 jako `ID_mesto_zeme_typ_obdobi` bez diakritiky a mezer. Používá ho tlačítko editoru a hromadné „Názvy“ v `BulkPlan`. Stabilní názvy souborů R3 jsou samostatný mechanismus (`CatalogMediaChanges`). | Nový generátor nesmí změnit R3. Staré generované názvy jsou rozpoznatelné vzorem „začíná ID a podtržítkem, neobsahuje mezery ani diakritiku“. |
| RV-05 | Akce `_delete` („Smazat…“) existuje v liště editace, v galerii je skrytá. Potvrzení dělá `DeleteDialog`. | Jde o umístění akce v profilu, ne o novou operaci. |
| RV-07B | `PlaceEntry` (Czech, German, Aliases) v `placeDictionary` verze 1 kód země nemá. | Rozšíření dat slovníku míst. Platí podmínky kompatibility v RV-07B. |
| RV-09 | `MediaDiagnosticsDialog` už buduje rekurzivní `DiskInventory` a `Concordance` s kandidáty `sameName`/`sameContent` a umožňuje ruční propojení po jednom. | Doplnit jen hromadné propojení jednoznačných kandidátů s náhledem. Nový skener ani index nevytvářet. |
| RV-10 | Tlačítko „Zrušit výběr“ (`ArchivistClearSelection`) i počítadlo `_chosen` existují v patičce galerie, ale jsou viditelné jen při nenulovém výběru. Ctrl+A vybírá vše. | Jde o umístění a objevitelnost a o doplnění Esc, ne o nový model výběru. |
| RV-11 | Přetažení souborů zpracovává jen `GalleryView`: vytvoří z obrázků **nové záznamy** (`CreateRecordsFromImagesAsync`). `RecordEditor` ani `RecordImageStrip` přetažení nepodporují. | Nejde o regresi editoru, ale o novou funkci. Ověřit, zda pokus uživatele nevytvořil nechtěné záznamy (přetažení na galerii). |
| RV-12 | Dnes jednoklik na kartu otevře profil (schváleno v 1.1.0), přepínač líc/rub je na kartě, Enter otevře profil a `ImageViewerForm` už existuje. | Změna schváleného chování 1.1.0. Viz rozhodnutí R-12 níže. |

## Povinný rozsah a volitelné položky (AGENTS.md § 0)

| Kategorie | Obsah |
| --- | --- |
| Povinné | RV-04A, RV-04B (bez hromadného vyčištění), RV-05, RV-06, RV-07A, RV-07B, RV-08, RV-09 (hromadné propojení jednoznačných shod), RV-10, RV-11, RV-12 podle rozhodnutí R-12. |
| Užitečná rozšíření (jen po schválení) | Hromadné generování názvů s náhledem, jednorázové vyčištění starých generovaných názvů, přetažení do dalších součástí vícedílných dokumentů. |
| Volitelné nápady | Cokoli dalšího nalezeného během práce: evidovat, neimplementovat. |

## Rozhodnutí k potvrzení před implementací

- **R-12 Jednoklik vs. dvojklik.** Požadavek „jednoklik náhled, dvojklik detail“ znamená, že jednoklik musí počkat na systémový interval dvojkliku (výchozí 500 ms), jinak by dvojklik nejdřív otevřel náhled. Každý jednoklik tak bude o tento interval opožděný. Alternativa podle Průzkumníku: jednoklik vybere a zaostří kartu, dvojklik nebo Enter otevře detail, mezerník nebo tlačítko lupy na kartě otevře náhled. Uživatel zvolí jednu variantu; bez volby platí původní požadavek s opožděným jednoklikem.
- **R-11 Rozsah přetažení.** Povinné je přetažení na líc a rub v editoru. Přetažení na galerii (nové záznamy) zůstává beze změny, ale musí být zřetelně odlišené (popisek cíle při tažení).

## RV-04A – Katalogové karty
- Varianta B: ID jako hlavní nadpis, nepovinný vlastní název jako druhý řádek, bez rezervovaného prostoru při prázdném názvu.
- Metadata bez duplicitního ID; zachovat typ, místo, období a štítky.
- Jednotné chování katalogu, kolekcí a Wishlistu.
- Zachovat editovatelné nepovinné pole Název a uložená data.

## RV-04B – Generátor názvů
- Zachovat a modernizovat existující generátor; tlačítko Navrhnout název.
- Přirozený popis z dostupného místa, motivu a období, bez ID, podtržítek a technických kódů. Vynechat prázdné údaje, nevymýšlet hodnoty.
- Ruční editace výsledku; potvrzení přepsání existujícího názvu.
- Prověřit všechny uživatele `BulkPlan.TitleOf` včetně hromadné akce „Názvy“; ta musí po změně používat nový formát nebo být výslovně zachována se starým (rozhodnout a zdokumentovat). Hromadné generování s náhledem je užitečné rozšíření.
- Generátor názvů záznamů nesmí ovlivnit stabilní názvy souborů R3.
- Staré generované názvy neměnit automaticky. Rozpoznání: vzor `^<ID>_` bez mezer a diakritiky. Předložit počet takových záznamů a návrh jednorázového vyčištění; nevytvářet migrační nástroj.

## RV-05 – Detail pohlednice
- Profesionální prezentační rozložení: dominantní obrazová plocha, zachování poměru stran, efektivní líc/rub/další součásti; chybějící rub nezabírá polovinu plochy.
- Zachovat a modernizovat existující Hero Header: výrazné ID, nepovinný název, lokalita, období, štítky, navigace a hlavní akce. Kompaktní výška; odstranit duplicity.
- Opravit oříznutí spodního panelu: využít celou dostupnou výšku, jeden hlavní vertikální scrollbar, všechny údaje dosažitelné, přepočet při změně velikosti. Ověřit DPI 100/125/150/200 % a krátké i dlouhé záznamy.
- Zpřístupnit existující akci „Smazat…“ i v detailu se stávajícím `DeleteDialog`; neměnit pravidla mazání souborů bez schválení.
- Logické skupiny lokality, zařazení, poštovních údajů, poznámek a ostatních existujících metadat.
- Zachovat všechny funkce a dostupnost údajů. Světlý/tmavý motiv, DPI a malé okno.

## RV-06 – Výkon editoru
- Změřit konstrukci, načítání slovníků, dat a médií, layout a první použitelné vykreslení; rozlišit první otevření po startu modulu a opakované otevření. Použít měřicí harness z HER-UX-06, stejný stroj a syntetický katalog 3 000 záznamů.
- Optimalizovat podle zjištěných příčin, nikoli naslepo. Cíl první otevření ≤ 500 ms, opakované ≤ 200 ms (medián ze tří běhů); doložit prostředí, metodiku, výsledky před/po a odchylky. Nesplnění cíle s doloženou příčinou předložit uživateli; cíl neměnit potichu.
- Zachovat izolaci draftů, validaci, ukládání, zrušení, přepínání záznamů a katalogů. Žádné zastaralé údaje ani blokování UI.

## RV-07A – Místa
- Vlastní hlavička Místa bez označení Katalog.
- Moderní seznam a detail místa, vyhledávání, filtr země, přidání/editace, alternativní názvy.
- Počet souvisejících záznamů a přechod do filtrované galerie namísto dlouhého textového výpisu.
- Zachovat stávající funkce slovníku.

## RV-07B – ISO-2 a integrace
- Kompletní offline číselník ISO 3166-1 alpha-2, české a anglické názvy. Zdroj dat s licencí povolující redistribuci, doporučeně Unicode CLDR (Unicode License v3), s uvedenou verzí, licencí a postupem aktualizace. Názvy nepřebírat z Wikipedie ani jiných zdrojů s nejasnou licencí. Data uložit v modulu Heritage (Archivist.Data); sdílenou knihovnu vytvořit jen při doložené potřebě dalšího modulu a po schválení.
- Místo má nepovinný ISO-2 kód současné geografické příslušnosti. Vyhledávání zemí podle kódu a názvů, filtrování a rozlišení stejnojmenných míst.
- Výběr místa doplní zemi a dostupný německý název do prázdných polí editoru. Konflikt s existující hodnotou vyžaduje potvrzení; ruční zadání zůstává možné. Pozdější změna slovníku nepřepisuje uložené záznamy.
- Minimální kompatibilní rozšíření: nová nepovinná vlastnost položky `placeDictionary` (např. `countryCode`) bez změny verze sekce, pokud ji starší verze bezpečně zachovává. Neznámé země ponechat neurčené, žádné hádání.
- Povinné testy kompatibility: katalog upravený verzí 1.2.0 otevřený a uložený verzí 1.1.0 nesmí ztratit `countryCode` ani jiná data (zachování neznámých vlastností). Pokud 1.1.0 vlastnost nezachová, zastavit a předložit návrh. Dále opakované otevření, Backup V2 a obnova.

## RV-08 – Dialog R3
- Existující výběr: vybrané záznamy první a předvolené. Bez výběru celý katalog; z detailu aktuální záznam. Zobrazit počty rozsahů.
- Zachovat náhled, potvrzení, kontrolu kolizí, žurnál, zotavení, obrazové vazby a mechanismus R3. Nezaměňovat generátor názvů záznamů s přejmenováním souborů.

## RV-09 – Dohledávání přesunutých obrázků
- Vycházet z existujícího `MediaDiagnosticsDialog`, `DiskInventory` a `Concordance` (rekurzivní soupis pod kořenem a kandidáti `sameName`/`sameContent` už existují). Nový skener ani index nevytvářet.
- Doplnit hromadné propojení: jen sloty s právě jedním kandidátem; shoda obsahem (`sameContent`) má přednost, samotná shoda názvem je jednoznačná jen tehdy, když jiný soubor stejného názvu pod kořenem neexistuje. Náhled před zápisem, souhrn opravených, nenalezených a nejednoznačných vazeb.
- Aktualizovat relativní cesty stávajícím bezpečným katalogovým zápisem. Platné vazby neměnit. Při duplicitách nehádat; nepřesouvat, nepřejmenovávat ani nemazat fyzické soubory.
- Bez skenování disku při vykreslování karet. Ověřit přetrvání opravy po restartu, souběh s R3 a zálohu/obnovu. Testovat pouze syntetické soubory, včetně scénáře přejmenované podsložky.

## RV-10 – Zrušení výběru
- Existující tlačítko „Zrušit výběr“ a počítadlo výběru přesunout nebo zviditelnit tak, aby byly dostupné z lišty galerie vedle „Vybrat vše“; nevytvářet druhé tlačítko ani paralelní model výběru. Zrušit výběr napříč stránkami, aktualizovat stav karet a dostupnost hromadných akcí.
- Jednotně katalog, kolekce a Wishlist. Esc pouze v kontextu galerie, bez konfliktu s dialogy, náhledem nebo editací.
- Ověřit výběr přes více stránek, filtry a následný dialog R3.

## RV-11 – Drag & Drop v editoru
- Nová funkce editoru (viz Ověřený výchozí stav). Prověřit, zda praktický pokus uživatele nevytvořil přetažením na galerii nechtěné záznamy; případně je vypsat, nemazat automaticky.
- Oddělené cílové plochy líc/rub v editoru, okamžitý náhled, alternativní výběr souboru, potvrzení nahrazení. Nové i existující záznamy. Další součásti vícedílných dokumentů jsou užitečné rozšíření.
- Soubor mimo složku médií se zpracuje stávající cestou R3 (`CatalogMediaChanges`: kopie se stabilním názvem, nikdy nepřepsat). Uložení vazeb až po potvrzení editace; zrušení nesmí poškodit původní soubory ani ponechat nežádoucí změny nebo osiřelé kopie bez záznamu v reportu.
- Při tažení zřetelně odlišit cíl: galerie = nové záznamy, editor = strana záznamu.
- Skutečný UI test přetažení z Průzkumníku Windows, líc i rub, nahrazení, uložení, zrušení, opětovné otevření; pouhá existence handleru nestačí. Pokud prostředí neumožní fyzický test, označit NOT RUN a předat k praktickému ověření.

## RV-12 – Interakce katalogových karet
- Podle rozhodnutí R-12. Výchozí požadavek: jednoklik na kartu otevře zvětšený náhled pohlednice (využít `ImageViewerForm`), dvojklik otevře detail záznamu. Náhled umožní přepnutí líc/rub a zavření Esc. Enter dál otevírá detail.
- Kliknutí na checkbox a přepínač líc/rub na kartě pouze mění výběr, resp. stranu; pravé tlačítko otevře kontextovou nabídku. Jednotně katalog, kolekce a Wishlist.
- Rozlišit jednoklik a dvojklik podle systémového intervalu; dvojklik nesmí nejprve otevřít náhled. Zrušit čekající akci při změně kontextu. Ověřit rychlé klikání, navigaci, chybějící snímky, interakci s výběrem a přístupnost (klávesnice, čtečka obrazovky).
- Změnu chování proti 1.1.0 uvést v changelogu.

## Pořadí realizace a kvalifikace
1. Krátké ověření aktuálního `main`, AGENTS.md, schématu a výchozí měření editoru na existující větvi `feature/heritage-1.2`. Bez samostatného auditního reportu; výsledky zapsat do tohoto dokumentu.
2. RV-04A/B, RV-10, RV-08 a RV-12 jako související úpravy galerie; RV-07B datový základ před RV-07A a finální integrací editoru.
3. RV-05, RV-07A, RV-09 a RV-11; dokončení RV-06 včetně měření výsledné verze.
4. Společná kvalifikace: cílené funkční testy, regresní testy Heritage, R3, záloha/obnova, kompatibilita dat (včetně otevření v 1.1.0), navigace, výkon na syntetickém katalogu 3 000 záznamů, vizuální důkazy světlý/tmavý motiv a různé DPI/velikosti.
5. Doložit akceptaci každého bloku, skutečné UI testy interakcí a přetažení, screenshoty detailu a míst, měření editoru před/po, testy přesunutých médií a obnovy. Rozlišit PASS/FAIL/NOT RUN; neoznačovat neprovedené testy jako úspěšné.
6. Izolovaný Release x64 kandidát, autorské předání a nezávislé review. Praktické ověření uživatelem. Teprve po výslovném souhlasu vydání 1.2.0, verze/changelog, merge a produkční sestavení dle AGENTS.md.

Checkpoint commity a push na `feature/heritage-1.2` po krocích 2, 3 a 5, pokud jsou schváleny v zadání etapy.

## Testovací rozpočet

- Funkční sada: přibližně 30 syntetických záznamů se 4 kolekcemi, líc/rub/další součásti, chybějící média, Wishlist, stylované štítky, místa s ISO-2 i bez něj a stejnojmenná místa.
- Přesunutá média: syntetický kořen s přejmenovanou podsložkou, jednoznačnými shodami názvem i obsahem a duplicitním názvem.
- Výkon: katalog 3 000 záznamů s harnessem HER-UX-06; galerie jen regresně proti výsledkům 1.1.0, editor s měřením před/po. Test 10 000 jen při doloženém problému a schváleném rozšíření.
- Kompatibilita: katalog upravený 1.2.0 otevřený a uložený 1.1.0; Backup V2 záloha a obnova.
- Závěrečná regrese podle AGENTS.md je součástí kroku 4.

## Orientační odhad náročnosti

| Bloky | Odhad čisté práce |
| --- | ---: |
| RV-04A, RV-04B, RV-10, RV-12 | 5–9 h |
| RV-05 | 4–6 h |
| RV-06 | 2–5 h (závisí na zjištěné příčině) |
| RV-07A, RV-07B | 6–10 h |
| RV-08, RV-09 | 3–6 h |
| RV-11 | 2–4 h |
| Kvalifikace, kandidát, předání | 5–8 h |

Celkem orientačně 27–48 hodin čisté práce. Plánovací odhad, nikoli garance; nezahrnuje čekání na schválení a nečekané vady.

## Akceptace

1.2.0 je připravena k review, pokud jsou všechny povinné bloky funkční ve skutečném nativním kandidátovi, rozhodnutí R-12 je implementováno podle volby uživatele, cíle RV-06 jsou splněny nebo jejich nesplnění je doloženo a schváleno, kompatibilita dat s 1.1.0 a Backup V2 je ověřena a výsledky jsou zdokumentovány s rozlišením PASS/FAIL/NOT RUN.

## Hranice
Bez reálných uživatelských dat v testech, bez změny ID, R3/R4, formátu obrazových vazeb nebo architektury Backup V2. Pouze nezbytné kompatibilní rozšíření slovníku míst. Bez dalších funkcí. Cíle výkonu a odhad náročnosti jsou návrhové, příčina zpomalení dosud nezměřena. Plán není implementace ani povolení k vydání.

---

## Stav předání (implementace `feature/heritage-1.2`, worktree `D:\Projects\RadimHub-HER12`)

### Výchozí audit a baseline měření (před změnami)
- **Kompatibilita `placeDictionary` s 1.1.0:** `NativeCatalog.EditPlace()` i `NativeCatalog.Write` v 1.1.0 modifikují přímo existující `JsonObject` položky jen na klíčích `cz`, `de`, `aliases`; novou nepovinnou vlastnost `countryCode` tedy 1.1.0 beze ztráty zachovává (bude doloženo přímým round-trip testem v RV-07B).
- **Výchozí výkon editoru (`HER-12-editor-perf`, Release `win-x64`, 3 000 záznamů, `1280 × 860`, 100 % DPI, medián 3 běhů):**
  - První otevření po startu modulu: **`692,14 ms`** (`[556,62; 692,14; 733,76]`) — nad cílem `≤ 500 ms`.
  - Opakované otevření: **`531,37 ms`** (`[430,61; 531,37; 567,27]`) — nad cílem `≤ 200 ms`.

### Checkpoint A – Galerie a interakce (HOTOVO)
- **RV-04A (Katalogové karty):** ID jako hlavní tučný nadpis, volitelný vlastní název jako druhý řádek bez rezervovaného prostoru při prázdném názvu, metadata bez duplicitního ID, zachované štítky; jednotně katalog, kolekce, Wishlist i režim seznamu (`GalleryView.cs`).
- **RV-04B (Generátor názvů):** `BulkPlan.TitleOf` modernizován na přirozený popis z místa, motivu/typu a období bez ID, podtržítek a technických kódů (vč. převodu `pre1945`/`post1945`); společný pro editor („Navrhnout název“ s potvrzením přepsání, dostupný i u nových záznamů) i hromadné úpravy; přidána detekce `BulkPlan.IsLegacyGeneratedTitle`; R3 beze změny (`BulkEdit.cs`, `RecordEditor.cs`, `ArchivistWorkspace.Editing.cs`).
- **RV-08 (Dialog R3):** Vybrané záznamy první a předvolené při nenulovém výběru, jinak Celý katalog, z detailu Aktuální záznam; všechny rozsahy zobrazují počty (`RenameImagesDialog.cs`, `ArchivistWorkspace.cs`).
- **RV-10 (Zrušení výběru):** Stávající počítadlo `ArchivistSelected` a tlačítko `ArchivistClearSelection` viditelné v liště galerie u všech pohledů, `Esc` v kontextu galerie ruší výběr napříč stránkami (`ArchivistWorkspace.Gallery.cs`, `ArchivistWorkspace.cs`).
- **RV-12 (Interakce karet, R-12):** Jednoklik (opožděný o `SystemInformation.DoubleClickTime`) otevírá zvětšený náhled `ImageViewerForm`, dvojklik a `Enter` otevírají profil; čekající akce se ruší při změně kontextu, klávese, pravém kliku, checkboxu a přepínači stran (`GalleryView.cs`, `ArchivistWorkspace.Gallery.cs`).
- **Testy Checkpointu A (Release `win-x64`):** `HER-12-A` (**PASS**), `HER-UX` (**6/6 PASS**), `AR-05B: bulk changes` (**PASS**), `AR-05B: parts` (**PASS**), `AR-05B: the pages` (**PASS**); 0 varování.

### Převzetí po Gemini (Claude, 21. 12. 2026)
- Výchozí stav: `HEAD` = `origin/feature/heritage-1.2` = `5e1aa21`, v pracovním stromu necommitnutá rozpracovaná práce Gemini (14 souborů, Checkpoint B). Strom se 2,5 min neměnil a žádný proces Gemini neběžel. Patch WIP byl před navázáním zazálohován do ignorovaného `artifacts/her12/gemini-wip/`. Práce na něj navazuje, nic nebylo resetováno.
- Kontrola integrace Checkpointu A: funkce zůstávají; jediná doložená vada je viz níže (zastaralé testy vůči RV-04B/RV-10, ne kód).

### Checkpoint B – Místa, detail a výkon editoru (HOTOVO, autorské ověření)
- **RV-07B (ISO-2):** `CountryCatalog` v `Archivist.Data` obsahuje úplný ISO 3166-1 alpha-2 (249 kódů) s českými a anglickými názvy z **Unicode CLDR 47** (`cldr-json` 47.0.0, `cldr-localenames-full`, `territories.json` pro `cs` a `en`). Mimo seznam jsou pseudo- a nadnárodní kódy CLDR (AC, CP, DG, EA, EU, EZ, IC, QO, TA, UN, XA, XB, XK, ZZ). Licence Unicode License v3 je v `src/Modules/Archivist/Archivist.Data/UNICODE-LICENSE.txt` a kopíruje se do výstupu jako `licenses/Heritage-CLDR-UNICODE-LICENSE.txt`. **Aktualizace:** stáhnout `cldr-json`, spustit `python tools/heritage-countries/generate.py <složka cldr-json> <verze>`; skript přepíše jen blok mezi značkami `// <cldr>` a `// </cldr>`.
  - Slovník míst má nepovinné `countryCode`. Hledá se podle CZ/EN názvu i kódu. Homonyma se rozlišují zemí (`Frýdlant [CZ]` / `Frýdlant [DE]`), neznámá země zůstane prázdná. Export/import slovníku zemi přenáší. `EditPlace` má zemi jako povinný argument, aby ji úprava omylem nesmazala.
  - Výběr místa v editoru doplní prázdnou zemi a německý název. Konflikt s vyplněnou hodnotou vyžaduje potvrzení, ruční i volný vstup zůstává. Změna slovníku záznamy nepřepisuje.
  - **Skutečný round-trip s 1.1.0** (`HER-12-B: real 1.1.0 round-trip`): DLL 1.1.0 (`15aaba0`) načtené v samostatném `AssemblyLoadContext` otevřou katalog 1.2.0 se zeměmi, upraví jedno místo, přidají nové a uloží. 1.2.0 pak potvrdí zachované `countryCode` a JSON-shodné nedotčené položky. **PASS.**
  - **Známé omezení 1.1.0:** 1.1.0 nezná zemi, takže při ručním sloučení dvou stejnojmenných míst v 1.1.0 může zemi homonyma ztratit. Data se neztratí jinak a 1.2.0 to nijak neovlivní.
  - **Backup V2:** do `--archivist-backup` (AR-07A round-trip) přidáno místo s `countryCode`. Záloha → obnova do jiného profilu je bajtově shodná a země zůstává. **PASS** (AR-07A i AR-07B).
- **RV-07A (Místa):** hlavička „Místa“, master/detail, hledání, filtr země nad seznamem (`ArchivistPlaceCountryFilter`), kompaktní řádky CZ/DE názvu a země. Detail ukazuje aliasy, „Současná země“ a počet záznamů. „Zobrazit v galerii“ nastaví filtr města (ne fulltext), počet výsledků odpovídá záznamům daného města.
- **RV-05 (Detail):** stávající hero hlavička bez nové komponenty: výrazné ID, nepovinný název (dlouhý se zalamuje, nekončí výpustkou), místo/období/štítky, navigace a akce bez duplicit. Dominantní obrázek drží poměr stran a chybějící rub nezabírá polovinu plochy. Detail má jeden hlavní svislý posuvník a spodní část se neořezává.
- **RV-06 (Výkon editoru):** příčinou byla plná synchronní výstavba a rozvržení všech polí. Pole se teď plní líně, rozvržení se odkládá (`_layoutDirty`, `SuppressArrange`). Stejný harness (`--only=HER-12-editor-perf`, Release win-x64, 3 000 záznamů, 1280 × 860, 100 %, medián 3), nové měření na tomto počítači:

  | Měření | Baseline (převzato od Gemini) | 1.2.0 (nově změřeno) | Cíl | Výsledek |
  | --- | ---: | ---: | ---: | --- |
  | První otevření | 692,14 ms | **251,85 ms** (250,49 / 251,85 / 302,16) | ≤ 500 ms | PASS |
  | Opakované otevření | 531,37 ms | **119,24 ms** (103,43 / 119,24 / 134,48) | ≤ 200 ms | PASS |

  Závěrečné přeměření proběhne v kvalifikaci.
- **Vizuální kontrola** (`HER-12-B: visual check`): Místa a krátký/dlouhý detail (začátek a konec po posunu) při 100/125/150/200 % emulovaného DPI ve světlém i tmavém motivu. Automaticky ověřeno: žádný druhý svislý posuvník, skrytý chybějící rub, neořezaný nadpis, dosažitelný konec. Screenshoty jsem prohlédl ručně. **NOT RUN:** skutečný monitor s vysokým DPI. Text `RichTextBox` se při emulaci DPI neškáluje a ikony navigace se kreslí nepřesně. Jde o artefakt emulace; kód navigace je stejný jako v 1.1.0.
- **Opravy při převzetí:**
  - Filtr země v horní liště Míst zúžil při 840 × 600 hledání na 32 px (regrese vůči 1.1.0, `AR-05B: the pages and dialogs fit`). Filtr je proto nad seznamem.
  - Test `AR-05A-01: pages of 300` očekával skryté počítadlo výběru. RV-10 ho záměrně ponechává viditelné („Vybráno: 0“, „Zrušit výběr“ neaktivní), takže test byl upraven.
  - Dva datové testy očekávaly formát názvů 1.7.0 (`ID_mesto_…`). **Rozhodnutí RV-04B:** hromadná akce „Názvy“ používá nový přirozený formát stejně jako editor; staré názvy rozpozná `IsLegacyGeneratedTitle` a automaticky je nepřepisuje.
- **Testy Checkpointu B (Release win-x64, 0 varování, nově naměřeno):**

  | Sada | Výsledek |
  | --- | --- |
  | `HER-12` (A, B ×3) | 4/4 PASS |
  | Datová sada `RadimHub.Archivist.Tests` | 226/226 PASS |
  | `AR-05B` | 9/9 PASS |
  | `AR-05A-01` | 1 PASS, 1 FAIL (dříve existující, viz níže) |
  | `--archivist-backup` | 2/2 PASS |
  | Plná UI sada `--archivist` před opravami | 78 PASS / 8 FAIL |

  Všech 8 selhání jsem pustil i na čistém 1.1.0 (`main` `15aaba0`). Dvě byly regrese 1.2.0 a jsou opravené (viz výše).

  **Dříve existující selhání (selhávají stejně v 1.1.0):**
  - `AR-04B nothing is clipped` (seznam při 956 × 721 × 1,25);
  - `AR-05A-01 keyboard… Enter goes to the detail`;
  - `AR-05C` stats drill-down (štítek „Jen hledané“);
  - `AR-06A image strip layout`;
  - `AR-06C front and back… ArchivistPrintRecord`;
  - `AR-07A settings (the way back)`.

  Kód těchto cest 1.2.0 nemění a 1.1.0 celou UI sadu nikdy nespouštěla.
- Pro round-trip test je potřeba `artifacts/her12/heritage-1.1.0` s DLL 1.1.0 (zkopírované z vydaného 1.1.0), nebo `HERITAGE_110_DLLS`.

### Checkpoint C – Přesunuté obrázky a přetažení v editoru (HOTOVO, autorské ověření)
- **RV-09 (hromadné propojení):** nový `MediaRelinkPlan` v `Archivist.Data` (`MediaRelink.cs`) staví jen nad existující `Concordance` a `DiskInventory` (rekurzivně pod kořenem médií), nový skener ani index nevznikl. Pravidla:
  - opravuje se jen vazba s diskem `absent`/`invalid`;
  - přednost má jediný kandidát se stejným obsahem; jinak stačí název, ale jen když pod kořenem žádný jiný soubor toho názvu není;
  - nejednoznačný kandidát, kandidát už použitý jinou vazbou (nebo neobrázek) a soubor, o který by se dělily dvě vazby, zůstávají k ručnímu párování;
  - zrcadlená strana hlavního dokumentu následuje líc;
  - `Apply` zapíše nové cesty v jednom katalogovém zápisu; vazbu změněnou od náhledu přeskočí; původní název zůstává.

  Soubory se nikdy nepřesouvají, nepřejmenovávají ani nemažou. V `MediaDiagnosticsDialog` je náhled přímo v seznamu (stav „Oprava podle názvu/obsahu“, cíl „→ cesta“), souhrn opravitelných, nejednoznačných, použitých a nenalezených vazeb a tlačítko „Opravit jednoznačné (N)…“ s potvrzením. Disk se čte jen při kontrole v dialogu, nikdy při vykreslování karet. Při nedokončeném přejmenování R3 (žurnál) se nic nezapíše.
  - **Omezení:** obsah chybějícího souboru aplikace bez exportu prohlížeče nezná. V diagnostice nativního katalogu proto rozhoduje jednoznačný název; shoda obsahem se uplatní, když je otisk znám (ověřeno testem s exportem prohlížeče).
  - **Opravená vada:** dialog po ručním spárování kontroloval znovu katalog z doby svého otevření, takže opravená vazba se dál ukazovala jako chybějící. Teď kontroluje aktuální verzi.
- **RV-11 (přetažení v editoru):** editor má nahoře sekci „Obrázky“ se dvěma cílovými plochami Líc a Rub (`ImageDropSlot`) u nových i existujících záznamů.
  - Každá plocha ukazuje uložený obrázek, okamžitý náhled nového souboru, „Vybrat soubor…“ jako alternativu a „Vrátit“. Přijme právě jeden podporovaný obrázek.
  - Nahrazení vyplněné strany vyžaduje potvrzení.
  - Soubor se jen zapamatuje: koncept je neuložený a zrušení nic nezapíše ani nezkopíruje.
  - Po uložení záznamu se strany připojí jedním zápisem stávající cestou R3 (`MediaFileAttachment.ResolveOrCopy`, stabilní název, nikdy nepřepsat). Kopie, kterou se nepodaří propojit, se v oznámení jmenuje.
  - Galerie během tažení souborů ukazuje pruh „Pustit sem = založit nové záznamy… Líc nebo rub záznamu připojíte v editoru.“
  - **Opravená vada:** nahrazení strany, jejíž soubor už nese stabilní název (`P000001_front.jpg`), končilo chybou „už existuje“. Platilo to i pro „Připojit / nahradit“ v detailu. Nyní se použije první volný název `…-2.jpg` a originál zůstane.
  - Možné nechtěné záznamy z dřívějšího přetažení na galerii v reálném katalogu uživatele: **NOT RUN**. Reálná data se v této etapě nečtou; ověří uživatel prakticky.
  - **Fyzické přetažení z Průzkumníku Windows: NOT RUN.** Automat nemůže řídit skutečné OLE přetažení. Testy volají stejné obsluhy `OnDragEnter`/`OnDragDrop` se skutečným `DataObject` (`FileDrop`), jaký předává Průzkumník. Praktické ověření přetažení líce a rubu předávám uživateli.
- **Testy Checkpointu C (Release win-x64, 0 varování, nově naměřeno):**

  | Test | Výsledek |
  | --- | --- |
  | Datová sada | 228/228 PASS (+2 RV-09) |
  | `RV-09 plan` | PASS. Obsah má přednost, jediný název stačí; dvojice názvů, použitý soubor a soubor pro dvě vazby se neopravují; neznámý disk nic nenabídne. |
  | `RV-09 repair` | PASS. Přejmenovaná podsložka, neplatná absolutní cesta, duplicitní název, chybějící soubor; jeden zápis; soubory beze změny (hash stromu); restart; zastaralý plán; R3 po opravě zachová bajty. |
  | `HER-12-C: bulk relink` (UI) | PASS. Náhled v seznamu, zrušení nic nemění, potvrzení, nová kontrola nad aktuálním katalogem, uložení po znovuotevření úložiště, soubory beze změny. |
  | `HER-12-C: front and back dropped` (UI) | PASS. Pruh nad galerií, uložený líc s náhledem, odmítnutí neobrázku a více souborů, rub bez otázky, náhrada líce s potvrzením (Ne/Ano), zrušení bez stopy, uložení (stabilní názvy, starý líc zůstal, originály beze změny, přesná kopie), znovuotevření, nový záznam přes „Vybrat soubor…“, odmítnutí bez složky médií. |
  | `HER-12-C: the editor fits` (UI) | PASS. Formulář editoru se 100/125/150/200 %, 1280 × 860 i minimální okno, světlý i tmavý motiv. Tento test je nový, protože AR-04B končí na dříve existující chybě dřív, než formulář zkontroluje. |
  | `--archivist-backup` | 2/2 PASS (Checkpoint B; RV-09/RV-11 Backup V2 nemění, zapisují běžným katalogovým zápisem) |
  | Plná UI sada `--archivist` | 81 PASS / 6 FAIL |
  | Výkon editoru (`HER-12-editor-perf`) | První otevření **263,48 ms** (261,60 / 263,48 / 326,90), opakované **116,72 ms** (114,30 / 116,72 / 118,05). PASS. |

  Všech 6 selhání plné UI sady má stejnou zprávu jako na čistém 1.1.0 (viz Checkpoint B). Regrese 1.2.0 v plné sadě nejsou.
- Vizuální kontrola: náhled diagnostiky před a po opravě, editor s novými obrázky, pruh nad galerií, editor při 100 % a 150 % ve světlém i tmavém motivu. Snímky jsou v ignorovaném `artifacts/her12/shots-c/` a prohlédl jsem je ručně. Opraven oříznutý text stavu v seznamu diagnostiky.

### Kvalifikace a izolovaný kandidát (autorské ověření, 21. 12. 2026)
Ověřeno na `091ee1f` + tento dokument. Release win-x64, .NET 10, 0 varování. Všechny výsledky jsou nově naměřené na tomto počítači, pokud není uvedeno jinak.

| Oblast | Výsledek |
| --- | --- |
| RV-04A, RV-04B, RV-08, RV-10, RV-12 (`HER-12-A`: karty, generátor názvů, rozsah R3, zrušení výběru, jednoklik/dvojklik, zrušení čekajícího náhledu) | PASS |
| RV-07B, RV-07A, RV-05 (`HER-12-B` ×3 včetně skutečného round-tripu s 1.1.0 a vizuálu 100–200 %) | PASS |
| RV-09, RV-11 (`HER-12-C` ×3) | PASS |
| RV-06 výkon editoru, 3 000 záznamů | PASS (263,48 / 116,72 ms, cíle 500 / 200 ms) |
| Datová sada Heritage (R3, žurnál, záloha, obnova médií, slovník, migrace, vazby) | 228/228 PASS |
| Plná UI sada Heritage | 81 PASS / 6 FAIL. Všech 6 jsou dříve existující selhání 1.1.0 se shodnou zprávou. |
| Backup V2 + Shell (`--archivist-backup`, se zemí místa) | 2/2 PASS |
| Kompatibilita s 1.1.0 (skutečné DLL 1.1.0: otevření, úprava, uložení) | PASS |
| Izolovaný kandidát (`--archivist-published`) | PASS |

**Izolovaný kandidát:**
- Umístění: `artifacts/her12/kandidat/candidate/RadimHub.Shell.exe`.
- Sestavení: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -p:ArchivistCandidateRoot=D:\Projects\RadimHub-HER12\artifacts\her12\kandidat\data -o artifacts/her12/kandidat/candidate`.
- Spouštěče: `artifacts/her12/kandidat/run-candidate.cmd` (profil `data`) a `run-candidate-obnova.cmd` (profil `data-obnova`).
- Bez profilu nebo s cizí cestou EXE skončí kódem 64 (7 variant, PASS).
- Proběhly 4 starty se syntetickými daty (130 záznamů s obrázky). Ověřeny zálohy médií, společná obnova do druhého profilu, restart EXE a nové starty obou profilů. Všechny skončily kódem 0, otisk katalogu je stejný, `.candidate.lock` se uvolnil a originály mají stejné SHA-256.
- Ostrý profil `%LOCALAPPDATA%\RadimHub` se nezměnil: poslední zápis je starší než sestavení kandidáta. `artifacts/current` ani reálná data se nepoužila.
- SHA-256: `RadimHub.Shell.exe` `F2925225…F95F`, `RadimHub.Archivist.dll` `CB29D7FC…083B`, `RadimHub.Archivist.Data.dll` `2BFC163F…2DA6`.
- Kandidát není produkční vydání. Na jiném počítači je ho nutné sestavit znovu (`artifacts/` se nepřenáší).

**NOT RUN:**
- skutečné přetažení z Průzkumníku Windows (líc, rub, nahrazení);
- skutečný monitor s vyšším DPI (jen emulace 125–200 %);
- 10 000 záznamů (bez schválení);
- kontrola, zda dřívější přetažení na galerii vytvořilo v reálném katalogu nechtěné záznamy;
- nezávislé review (provede Ruby).

**Známá omezení a zbývající vady:**
- 6 dříve existujících selhání UI sady z 1.1.0 (AR-04B seznam při 956 × 721 × 1,25; AR-05A-01 Enter; AR-05C štítek Wishlist; AR-06A pás obrázků; AR-06C tisk záznamu; AR-07A cesta zpět). Mimo rozsah 1.2.0; doporučuji samostatný úklid testů.
- Při ručním sloučení stejnojmenných míst v 1.1.0 se může ztratit země homonyma.
- RV-09 v nativní diagnostice rozhoduje jednoznačným názvem, protože obsah chybějícího souboru není znám.
- Ikony navigace a text `RichTextBox` se při emulaci DPI kreslí nepřesně (artefakt emulace, kód stejný jako v 1.1.0).

**Verze:** nemění se, vydání schváleno nebylo. Při schváleném vydání:
- `RadimHub.Archivist` 1.1.0 → **1.2.0** (nové funkce);
- `RadimHub.Archivist.Data` 1.0.0 → **1.1.0** (slovník zemí, `countryCode`, `MediaRelinkPlan`; kompatibilní rozšíření);
- Shell 0.15.0 beze změny (`ArchivistCandidate` je jen přepínač sestavení).

**Autorský verdikt: CONDITIONAL GO** pro nezávislé review a praktické vyzkoušení izolovaného kandidáta. Podmínky před vydáním:
1. praktické ověření přetažení z Průzkumníku a zobrazení na skutečném displeji s vyšším DPI;
2. nezávislé review.

Merge do `main`, vydání, `artifacts/current` a verze vyžadují samostatný souhlas uživatele. Toto je autorské ověření, nikoli nezávislé review.

## HER-12-REVIEW-FIX – opravy po nezávislém review a praktickém testování

### Schválené zadání (uživatel, 21. 12. 2026)
Výchozí auditovaný commit `45a4a79`, verdikt review **NO-GO**. Všechny bloky v jednom zadání, bez průběžného schvalování. Nepřidávat funkce, neměnit datový model ani architekturu zálohování, zachovat funkční části 1.2.0. Bez merge do `main`, změny verzí a zásahu do `artifacts/current`. Vydání podléhá novému nezávislému review a praktickému schválení uživatelem.

- **FIX-01 Galerie:**
  - rozložení ID, názvu, metadat a štítků s dostatečnými vnitřními okraji, bez překrývání;
  - výška karet při všech měřítkách;
  - prázdný název bez vlastního řádku;
  - jednotně katalog, kolekce a Hledám.
- **FIX-02 Zrušení výběru:** tlačítko v horní liště galerie. Tlačítko i počítadlo jsou trvale viditelné; bez výběru je tlačítko neaktivní. Rušení výběru napříč stránkami zůstává.
- **FIX-03 Detail:**
  - skutečná vizuální modernizace `RecordProfile` se zachovaným Hero Headerem;
  - textový ReportView nahrazen sekcemi metadat bez duplicit a bez ztráty údajů;
  - obrazová plocha efektivně využitá;
  - žádné oříznutí, jeden svislý posuvník;
  - navigace a akce zachované.
- **FIX-04 Editor:**
  - skutečná vizuální modernizace (hierarchie, sekce, rozestupy, využití plochy);
  - líc a rub integrované v rozložení;
  - zachované Drag & Drop, generátor názvů, editační funkce, bezpečnost konceptů a výkon RV-06.
- **FIX-05 Kvalifikace:**
  - testy kontrolují skutečně vykreslený obsah: oříznutí, překryvy a duplicity;
  - krátký i dlouhý záznam, chybějící rub, dlouhý název, více štítků;
  - světlý i tmavý motiv, DPI 100/125/150/200 %, nejmenší, běžné i maximalizované okno;
  - cílené regrese Heritage, R3, Backup V2 a výkon editoru.
- **Předání:**
  - nový izolovaný kandidát Release x64 (commit, spouštěč, SHA-256);
  - snímky přímo z kandidáta a porovnání před/po pro galerii, detail a editor;
  - dokumentace a push.

### Provedené opravy (commit `1af871c`)
- **FIX-01 Galerie (`GalleryView`):**
  - Jeden model rozložení karty (`CardParts`). Podle něj se kreslí, klikání ho zasahuje a ověřují ho testy.
  - Výška karty je součtem stejných částí včetně vnitřního okraje 12 px ze všech stran.
  - Příčina původní vady: výška nepočítala horní okraj nad obrázkem. Štítky proto končily 2–3 px od hrany a v Hledám se o 4 px překrývaly s řádkem „Zdroj:“.
  - Řádek pro název mají karty stránky jen tehdy, když ho má některý záznam. Karta bez vlastního názvu nemá prázdný řádek.
  - Katalog, kolekce i Hledám používají stejný model.
- **FIX-02 (`ArchivistWorkspace.Gallery`):**
  - „Vybráno: N“ a „Zrušit výběr“ jsou trvale v horní liště; bez výběru je tlačítko neaktivní.
  - V širokém okně jsou na konci řádku voleb. V úzkém jsou vpravo vedle vyhledávání a volby přejdou na druhý řádek.
  - Lišta se přepočítává jen tehdy, když je vidět, takže návrat z detailu zachová polohu v galerii.
- **FIX-03 Detail (`RecordProfile`, nový `FactSheet`):**
  - Hero Header: akcentní pruh, WANTED, ID · typ, název, všechny štítky.
  - Textový ReportView je nahrazen kartami sekcí kreslenými ze stejného `ReportText`, ve 1–3 sloupcích podle šířky. Dlouhé hodnoty mají celou šířku karty.
  - Hlavička nic neopakuje: typ, ID a štítky nejsou v sekcích. Zrušeny duplicitní karty „Lokalita a zařazení“ a „Poštovní údaje“.
  - Obrazová plocha se zvětšuje s oknem.
  - Je jeden svislý posuvník a výška sekcí je přesně spočtená, takže se nic neořízne. Ctrl+C a kontextová nabídka kopírují celý text.
  - Textový ReportView zůstává jen pro prázdný katalog.
- **FIX-04 Editor (`RecordEditor`, `ImageDropSlot`):**
  - Sekce jsou karty s vlastním povrchem: Obrázky, Základní údaje, Údaje dokumentu, Pošta, Místo a GPS, Hledám, Součásti.
  - Ve dvou sloupcích (od 900 px) jsou vlevo obrázky, místo a součásti, vpravo údaje; pořadí Tab odpovídá čtení.
  - Líc a rub jsou v kartě Obrázky s výškou podle šířky. Odstraněn duplicitní náhledový panel vpravo.
  - Hlavička má akcentní pruh a oddělovače.
  - Drag & Drop, generátor názvů, koncepty a validace se nezměnily.
- **FIX-05 Testy:**
  - `Her12ReviewGallery`, `Her12ReviewProfile`, `Her12ReviewEditor` ověřují matici DPI 100/125/150/200 % × světlý/tmavý motiv × nejmenší / 1280×860 / maximalizované okno.
  - Kontrolují geometrii i vykreslené pixely: části uvnitř okrajů, nic se nepřekrývá, text se vejde a je skutečně vykreslený, pod obsahem nic není.
  - Kontrolují také, že každý údaj je v detailu právě jednou, že je jeden posuvník a že je dosažitelný konec detailu i editoru.
  - Krátký záznam, prázdný název, chybějící rub, dlouhý záznam (9 řádků poznámky, příloha, neznámá pole), dlouhý název s 12 štítky, Hledám, kolekce i nový záznam.
  - `CheckForm` kontroluje pole uvnitř karet.
  - Ověřeno, že testy nejsou bezzubé: po dočasném vrácení chybného výpočtu výšky test galerie selhal na „tags … is outside the padding“.

### Ověření (nově naměřeno 21. 12. 2026 na commitu `1af871c`)
| Oblast | Výsledek |
| --- | --- |
| HER-12 A/B/C + 3 nové testy REVIEW-FIX | 10/10 PASS. Galerie: 1 076 karet geometricky, 672 z nich i v pixelech. |
| HER-UX-03/04/06 (návrat do galerie, kolekce, DPI) | PASS |
| Plná UI sada Heritage `--archivist` | 85 PASS / 6 FAIL. Všech 6 selhání má shodnou zprávu jako na čistém 1.1.0 (AR-04B seznam 956×721×1,25; AR-05A-01 Enter; AR-05C štítek Wishlist; AR-06A pás; AR-06C tisk; AR-07A cesta zpět). |
| Datová sada (R3, žurnál, zálohy, obnova, slovník, vazby) | 228/228 PASS |
| Backup V2 (`--archivist-backup`) | 2/2 PASS |
| Výkon editoru, 3 000 záznamů | PASS. První otevření 220,82 ms (219,13 / 220,82 / 273,10), opakované 101,32 ms (96,18 / 101,32 / 104,99); dříve 263,48 / 116,72 ms. |
| Izolovaný kandidát `--archivist-published` | PASS: 4 starty s kódem 0, stejný otisk katalogu `2219347e…1500` |

Průběh: první plný běh odhalil dva nepřevedené testy (pořadí patičky, starý `Detail` po restartu). Druhý běh odhalil skutečnou vadu nové lišty: skrytá lišta se přepočítala na jeden řádek a návrat z detailu změnil výšku galerie. Obojí je opraveno a třetí běh je výše.

### Izolovaný kandidát a snímky
- Commit: `1af871c`. Spouštěč: `artifacts/her12/review-fix/kandidat/run-candidate.cmd`; druhý profil: `run-candidate-obnova.cmd`.
- Sestavení: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -p:ArchivistCandidateRoot=D:\Projects\RadimHub-HER12\artifacts\her12\review-fix\kandidat\data -o artifacts/her12/review-fix/kandidat/candidate`.
- SHA-256:
  - `RadimHub.Shell.exe` `4f693209b2caa87f66b1464013765aa4dbd52de575871d22245b29cf5951db79`;
  - `RadimHub.Archivist.dll` `0a7179b219a35d67b4014886c38cf6a545eaa9c2f6bf3f27ae88756bfd2851a8`;
  - `RadimHub.Archivist.Data.dll` `71dfb9fe3ae26148c63a38686d1ce9ac3cd86736c174a29a9d1e95e5d2fe2773`.
- Snímky jsou pořízené přímo z kandidátů průchodem 12 publikovaného háčku (`Her12ReviewShots.cs`, syntetická sada `Her12Fixture`). Pokrývají galerii 80/100/140 %, dlouhé karty, detail (krátký, dlouhý + konec, bez rubu, dlouhý název + konec), editor (začátek, konec), kolekci a Hledám ve 3 oknech × 2 motivech.
  - před (`45a4a79`): `artifacts/her12/review-fix/pred/` (84 snímků);
  - po (`1af871c`): `artifacts/her12/review-fix/po/` (84 snímků);
  - porovnání vedle sebe: `artifacts/her12/review-fix/porovnani/` (13 snímků: galerie, Hledám, kolekce, detail, editor).
- Vizuální kontrola: snímky jsem prohlédl ručně. Na jejich základě opraveno: zúžené vyhledávání v nejmenším okně, dlouhé poznámky v úzkém sloupci, nevyvážené sloupce editoru a příliš široké sekce v maximalizovaném okně.

### Stav předání
- **Hotovo:** FIX-01 až FIX-05, kandidát, snímky před/po, dokumentace.
- **NOT RUN:**
  - skutečný monitor s vyšším DPI (jen emulace 125–200 %; snímky kandidáta jsou při 100 %);
  - skutečné přetažení z Průzkumníku;
  - čtečka obrazovky nad novými sekcemi detailu (sekce jsou kreslené a čtečka dostane celý text detailu jako jeden dokument);
  - nezávislé review.
- **Ostrý profil:**
  - V ostrém profilu `%LOCALAPPDATA%\RadimHub` se nezměnila data modulů.
  - `Shell/settings.json` má čas zápisu 21. 12. 15:00:54, kdy běžela plná UI sada. Testy i kandidát podle kódu používají vlastní izolované cesty a příčinu jsem nedohledal: mohl to být i ruční start aplikace. Neověřeno.
  - Na výslovnou žádost uživatele je v `artifacts/current` 21. 12. 2026 běžné (neizolované) sestavení Release win-x64 z `8ad0328` pro praktické vyzkoušení na ostrém profilu: 537 souborů, SHA-256 shodné se sestavením, `RadimHub.Shell.exe` `fc3683eb…736dbb691`. Verze modulů jsou zatím 1.1.0 / Data 1.0.0. Návrat na 1.1.0 je nové sestavení z `main`; data 1.2 čte i 1.1.0 (ověřeno v kvalifikaci).
- **Známá omezení:**
  - 6 dříve existujících selhání UI sady z 1.1.0 (beze změny).
  - Enter v galerii dál fokusuje „‹ Galerie“, ne obsah detailu (AR-05A-01 už v 1.1.0).
  - Při nejmenším okně a velkých kartách je karta vyšší než viditelná plocha galerie. Galerie se posouvá a nic se neořízne.
- **Verze:** nemění se. Při schváleném vydání platí návrh z kvalifikace výše.
- **Autorský verdikt:** připraveno k novému nezávislému review a praktickému vyzkoušení kandidáta. Nejde o nezávislé review.

### Sloučení do `main` (21. 12. 2026)
- Uživatel schválil sloučení `feature/heritage-1.2` do `main`, a to výslovně **bez schválení produkčního vydání Heritage 1.2.0**.
- Verze se nemění: Heritage 1.1.0, Data 1.0.0, Shell 0.15.0, bez záznamu v CHANGELOG.
- Produkční publikace ani aktualizace `artifacts/current` k sloučení nepatří. V `artifacts/current` zůstává uživatelem vyžádané sestavení z `8ad0328`; kód je stejný jako ve sloučené větvi, změnila se jen dokumentace.
- **Otevřené body před vydáním 1.2.0:**
  1. Přepracování katalogové karty pohlednice podle nového grafického návrhu. Návrh v repozitáři zatím není; rozsah se schválí samostatně.
  2. Tři nevyřešené nálezy k místům a párování médií z review a praktického testování. Jejich přesné znění v repozitáři zatím zapsané není; doplní se z reportu review před další opravou.
  3. Objasnění změny `Shell/settings.json` v ostrém profilu (zápis 21. 12. 2026 v 15:00:54). Ostatní data ostrého profilu se po 11:09 nezměnila. Testovací kód, který `settings.json` zapisuje, používá izolované kořeny; příčina neověřena.
  4. Prezentační detail pohlednice podle [schváleného vizuálního návrhu 21. 12. 2026](HERITAGE_DETAIL_DESIGN.md) (nahrazuje rozložení detailu z RV-05). Realizace samostatně ke schválení.
- Dále platí NOT RUN a známá omezení výše. Vydání 1.2.0 vyžaduje nové nezávislé review, praktické schválení uživatelem, schválení verzí a changelogu.

## Vydání Heritage 1.2.0 (21. 12. 2026)
- **Schválení:** uživatel schválil vydání verze a sloučení `feature/heritage-detail` (obsahuje práci 1.2 z `main` a [prezentační detail](HERITAGE_DETAIL_DESIGN.md)) do `main`. **Nezávislé review před vydáním neproběhlo, vydání je rozhodnutím uživatele** (dříve požadovaná podmínka „nové nezávislé review“ tím padá).
- **Verze:** `RadimHub.Archivist` 1.1.0 → **1.2.0**, `RadimHub.Archivist.Data` 1.0.0 → **1.1.0** (podle návrhu z kvalifikace, navíc kompatibilní `IMapTileCache`), Shell 0.15.0 a ostatní komponenty beze změny. Záznam 1.2.0 v `src/Modules/Archivist/CHANGELOG.md` popisuje i datovou knihovnu (nemá vlastní changelog); `docs/MODULE_VERSIONING.md`, `docs/INDEX.md`, `docs/ROADMAP.md` aktualizovány.
- **Otevřené body z předchozího sloučení:** bod 4 (prezentační detail) je realizován a vydán. Bod 1 (nový grafický návrh katalogové karty pohlednice) řešil návrh detailu jako odpověď na nevzhledný detail; pokud byla myšlena karta v galerii, zůstává otevřený. Body 2 (tři nálezy k místům a párování médií) a 3 (změna `Shell/settings.json` v ostrém profilu) zůstávají otevřené a přecházejí do další verze.
- **Ověření před vydáním (nově naměřeno na kódu vydání, Release):**
  - Rozsah: vydání mění jen Heritage a jeho datovou knihovnu, Shell ani jiné moduly kód nemění. Proto úplná sada Heritage (`--archivist`) místo celé sady RadimNexusu.
  - `RadimHub.Archivist.Tests` (data, migrace, žurnály, zálohy): **228 PASS, 0 FAIL**.
  - Úplná UI sada `--archivist`: **87 PASS, 7 FAIL.** Pět selhání má stejnou zprávu jako známá selhání z 1.1.0 (AR-04B seznam při 956 × 721 × 1,25; AR-05A-01 Enter; AR-05C štítek Hledám; AR-06A pás obrázků; AR-07A cesta zpět). AR-06C tisk z detailu už prochází. `HER-12-B: real 1.1.0 round-trip` selhal jen chybějícími DLL 1.1.0 v tomto checkoutu; se stejnými DLL 1.1.0 (`HERITAGE_110_DLLS`) **PASS**. `AR-05A-03` selhal v úplném běhu výjimkou GDI+ „Parameter is not valid“ při vytváření bitmapy snímku (`ShellUiTests.Capture`), samostatně **PASS 5/5**; editor tato práce nemění, vyhodnoceno jako přechodné selhání prostředí v dlouhém běhu.
  - `SET-11` (parser changelogu v Shellu): PASS. `AR-04A` ověřuje verzi 1.2.0 na kartě Domů: PASS. Verze sestavení: `RadimHub.Archivist.dll` 1.2.0, `RadimHub.Archivist.Data.dll` 1.1.0.
  - Výsledky HER-DETAIL (UI testy detailu, výkon, kandidát, vizuální kontrola) převzaty z [HERITAGE_DETAIL_DESIGN §10](HERITAGE_DETAIL_DESIGN.md#10-stav-předání); kód UI se od nich nezměnil.
- **NOT RUN:** celá sada RadimNexusu (jiné komponenty beze změny), nezávislé review, fyzické přetažení z Průzkumníku, skutečné DPI a vysoký kontrast Windows, skutečný NAS.
- **`artifacts/current`:** vydáním se neaktualizuje; obsahuje dřívější sestavení z `8ad0328` (verze 1.1.0). Aktualizace na sestavení vydání 1.2.0 jen na žádost uživatele. Git `artifacts/` nepřenáší.
