# RH-081 · Mastermind – modernizace pracovního prostředí (MM-UX)

**Stav:** **RH-081 uzavřen a vydán 17. 12. 2026** jako **Mastermind `0.2.0`** (Shell `0.13.0` a ostatní komponenty beze změny). Sloučeno z `feature/mastermind-modernization` do `main`.  
**Větev:** `feature/mastermind-modernization` (založena z `main` `3bf33a0`, vydaný Mastermind `0.1.0` a Shell `0.13.0`).  
**Předchozí etapa:** [MASTERMIND_RH065.md](MASTERMIND_RH065.md) (RH-065 uzavřen 17. 12. 2026).  
**Závazné standardy:** [AGENTS.md](../AGENTS.md), [MODULE_DESIGN_GUIDELINES.md](MODULE_DESIGN_GUIDELINES.md), [ROADMAP.md](ROADMAP.md).

### Schválené doplňující podmínky (17. 12. 2026)

1. Odstranění vlastního motivu z knihovny nesmí poškodit vzhled existujících ani otevřených dokumentů, které jej používají.
2. Úpravy spojnic a rozložení nesmí způsobit regresi ostatních podporovaných struktur (*Myšlenková mapa*, *Strom*, *Volné rozložení*).
3. Přepínání panelů, soustředěného režimu a kontextů inspektoru nesmí způsobit ztrátu rozpracovaných změn (inline editace textu ani rozpracovaného obsahu v inspektoru).

---

## 0. Návrh ke schválení (podle AGENTS.md § 0)

### 0.1 Záměr a uživatelský scénář

Mastermind `0.1.0` splnil funkční rozsah prvního vydání (čtyři struktury, motivy, obrázky, odznaky, více listů, knihovna, export PNG/PDF, Backup V2), ale jeho uživatelské rozhraní vzniklo účelově jako první funkční vrstva nad WinForms a má výrazné ergonomické i vizuální nedostatky (téměř 40 % šířky okna obsazují pevné nesbalitelné/nenastavitelné panely, horní lišta používá systémový `ToolStrip` s bílými prvky v tmavém motivu, inspektor není kontextový, obsah uzlu je odsunut do modálního okna, výběr struktur a motivů je čistě textový a organizační diagram má nevýraznou hierarchii spojnic a rozestupů).

Cílem **RH-081 (MM-UX)** je přeměnit Mastermind na profesionální, klidný a ergonomický desktopový editor myšlenkových map inspirovaný Xmindem při zachování designového jazyka RadimNexusu:

- **Prostředí:** osobní Windows 10/11 desktop jednoho uživatele, offline a portable provoz v RadimNexusu (`WinForms` + `SkiaSharp`, `.NET 10`).
- **Očekávaný objem dat:** běžné mapy 20–50 uzlů, rozsáhlejší mapy ~200 uzlů, velikost dokumentu do 10–16 MiB, jednotky až desítky spravovaných map v knihovně (limit Backup V2 zůstává 63 map).
- **Způsob použití:** rychlá práce klávesnicí i myší na maximální ploše pro mapu, úprava vybraného tématu přímo v pravém kontextovém inspektoru bez modálních dialogů, přehledné přepínání listů přímo u plátna, volitelné skrytí všech rušivých prvků v soustředěném režimu.

### 0.2 Minimální funkční řešení, technická implementace a vymezení mimo rozsah

**Co je součástí (MM-UX-02 až MM-UX-07):**
1. **Kompaktní horní nástrojová lišta (MM-UX-02):** náhrada systémového `ToolStrip` čistou Fluent lištou (44 log. px) se seskupením globálních dokumentových a kontextových editačních akcí, vlastními vektorovými ikonami, tooltipy se zkratkami, nabídkou pro méně časté akce a adaptivním zkrácením na 840 px bez přetečení.
2. **Kontextový inspektor a nastavitelné boční panely (MM-UX-03):** 4 kontexty inspektoru (*Dokument a plátno*, *Téma*, *Více témat*, *Vztah*), tematické sekce včetně přímé editace obsahu uzlu (poznámka, odkaz, ikona, priorita, zaškrtávátko, obrázek) bez nutnosti modálního okna `Obsah tématu…`; sbalitelný levý panel Knihovny i pravý inspektor přes existující `RatioSplitContainer` a samostatné svislé posouvání `PanelScroll.Attach`/`ApplyTheme`; trvalé uložení rozložení do `Modules/Mastermind/workspace.json` přes existující `RadimHub.Storage.DocumentFile` + `LocalStoragePath.Require` + `enterWriter` (vzor `CalendarLayoutStore`, mimo složku `managed/maps`, aby zůstal nedotčen kontrakt Backup V2).
3. **Vizuální galerie struktur a motivů (MM-UX-04):** 2×2 galerie vektorových náhledů všech 4 stávajících struktur (*Myšlenková mapa*, *Strom*, *Organizační diagram*, *Volné rozložení*) a vizuální galerie továrních i vlastních motivů se skutečnými barvami, dostupné z horní lišty i kontextu Dokument/Plátno.
4. **Plátno, listy a soustředěný režim (MM-UX-05):** volitelná jemná bodová mřížka (architektonicky vyloučená z PNG/PDF exportů), spodní kompaktní lišta listů + plovoucí nenápadné ovládání přiblížení (`− | 100 % | + | Přizpůsobit`), konzistentní posouvání plátna a zoom, čitelné zvýraznění výběru a hoveru včetně indikace cíle přetažení větve a tlačítka sbalení/rozbalení větve, zachování pohledu při Undo/Redo a dočasný soustředěný režim (`F11` / `Ctrl+Shift+F`) s přesným návratem původního rozložení.
5. **Organizační diagram a vizuální konzistence struktur (MM-UX-06):** zarovnání úrovní při různě vysokých uzlech, oddělení sousedních podstromů od přímých sourozenců, čistá sdílená sběrnice u lomených spojnic a kultivované vertikální vedení spojnic v organizačním diagramu; kontrola a sjednocení rozestupů a sběrnic i ve strukturách *Myšlenková mapa* a *Strom*, plné zachování ručních pozic ve *Volném rozložení*.
6. **Cílené ověření a izolovaný kandidát (MM-UX-07):** ověření všech 11 požadovaných scénářů na mapách 20–50 a ~200 uzlů + kompatibilita dokumentů 0.1.0 a Backup V2 + izolovaný Windows x64 kandidát v `artifacts/mm-ux/candidate`.

**Co výslovně NENÍ součástí:**
- Žádný přepis datového modelu ani změna formátu `.mmind` (plná zpětná i dopředná kompatibilita s Mastermind `0.1.0`).
- Žádné nové diagramové struktury (časová osa, rybí kost, matice, kombinované layouty).
- Žádný import `.xmind`, XLSX/CSV, více současně otevřených dokumentů, vložené přílohy, asociace souborů Windows.
- Žádný rozměrný Office ribbon ani plošné změny v jiných modulech či v `RadimHub.Backup` / `RadimHub.Restore` / `RadimHub.Shell` (kromě případné izolované definice cesty kandidáta `artifacts/mm-ux/data` pro testovací sestavení).
- Žádné nové NuGet balíčky ani externí knihovny (vše nad stávajícím `WinForms`, `SkiaSharp` a `RadimHub.Controls`).
- Žádné dlouhé benchmarky, velkoobjemové zátěžové testy ani plošná regrese bez samostatného schválení.

### 0.3 Rozlišení požadavků

#### Nutné požadavky (součást MM-UX-02 až MM-UX-07)

| ID | Požadavek | Konkrétní zdůvodnění z auditu |
| --- | --- | --- |
| UX-N01 | Náhrada systémového `ToolStrip` vlastní kompaktní Fluent lištou (44 px) s logickými skupinami, vektorovými ikonami a overflow/zkrácením pro 840 px | Systémový `ToolStripComboBox` má v Dark motivu ostrý bílý rámeček a bílou šipku; 14 neuspořádaných položek při 840 px přetéká a chybí přepínače levého panelu, mřížky a soustředěného režimu. |
| UX-N02 | Sbalitelný levý panel Knihovny i pravý inspektor s nastavitelnou šířkou (`RatioSplitContainer`) a nezávislým svislým posuvem (`PanelScroll.Attach`/`ApplyTheme`) | Oba panely dnes zabírají pevných 498 px (~40 % plochy), levý panel nejde ručně skrýt ani zobrazit pod 1040 px, inspektor má v Dark motivu světlý posuvník a kolečko mění hodnoty v `ComboBox`/`NumericUpDown` (porušení RH-080). |
| UX-N03 | Kontextový inspektor pro 4 stavy (*Plátno*, *1 uzel*, *Více uzlů*, *Vztah*) s tematickými sekcemi a přímou editací obsahu uzlu bez modálního okna | Dnes je 19 řádků v jedné ploché tabulce se zašedlými prvky, `Obsah tématu…` vyžaduje modální okno s bílými nativními `ComboBox`y a vztahy nelze vybrat ani editovat. |
| UX-N04 | Zachování výběru, fokusu a rozpracovaných úprav při otevírání/zavírání panelů a ukládání rozložení do `workspace.json` (`RadimHub.Storage.DocumentFile`) | Klik na `Vlastnosti` dnes volá `Finish()` a krade fokus; rozložení panelů a mřížky se po restartu ztrácí. |
| UX-N05 | Vizuální galerie 4 struktur (2×2 vektorové náhledy) a vizuální galerie továrních i vlastních motivů | Textový `ComboBox` struktur a textové menu motivů neukazují vzhled před aplikací. |
| UX-N06 | Volitelná jemná bodová mřížka (vyloučená z exportu), spodní lišta listů, nenápadný plovoucí zoom ovladač, čitelné zvýraznění výběru, zachování pohledu při Undo/Redo a soustředěný režim s návratem rozložení | Chybí mřížka, listy jsou schované v horním menu, spodní pasivní lišta duplikuje Shell a ořezává se při 840 px, `Undo`/`Redo` násilně resetuje zoom přes `Fit()`, chybí soustředěný režim. |
| UX-N07 | Optimalizace organizačního diagramu (zarovnání úrovní, oddělení podstromů, sdílená sběrnice spojnic) a vizuální konzistence všech 4 struktur při zachování ručních pozic `Free` | V `Organization.png` se sousední podstromy slévají (stejná 18px mezera), různě vysoké uzly rozbíjejí zarovnání podúrovní a křivky se shlukují pod kořenem; stejná mezera mezi větvemi a nejednotná sběrnice u `Elbow` se týkají i `Mind` a `Tree`. |
| UX-N08 | Náhrada všech nativních `ComboBox`/`TextBox`/`ListBox` v Mastermindu (levý panel, inspektor, dialogy) sdílenými Fluent prvky a doplnění rámečku u světlých barevných vzorníků | V Dark motivu svítí bílé systémové `ComboBox`y (`Obsah.png`) a ostrý bílý okraj `ListBox`u (`MM03-kandidat-editor.png`); v Light motivu splývají bílé vzorníky (`#FFFFFF`, `#F6F8FC`) s pozadím panelu (`Mind.png`). |

#### Užitečná rozšíření (navržena k zahrnutí v rámci schválených bloků – bez nových závislostí)

| ID | Rozšíření | Blok | Dopad |
| --- | --- | --- | --- |
| UX-E01 | Inline neblokující vyhledávací lišta přímo nad plátnem (`Ctrl+F`, Další/Předchozí, počet zásahů napříč listy) místo modálního okna `FindTopic` | MM-UX-02 / 05 | Nízký (nahrazuje 45 řádků modálního dialogu), výrazně plynulejší průchod výsledky. |
| UX-E02 | Možnost smazat uživatelský motiv přímo v galerii motivů (s potvrzením) | MM-UX-04 | Minimální (~10 řádků nad `ChangeLibrary`), doplňuje správu vlastních motivů. |
| UX-E03 | Vizuální indikace cílového uzlu při přetažení větve (`Attach`), změna kurzoru při posunu/najetí a nenápadné tlačítko sbalení `−` u vybraného/najetého uzlu s dětmi | MM-UX-05 | Nízký, výrazně zpřehledňuje manipulaci na plátně. |
| UX-E04 | `Ctrl+klik` na linku vztahu nebo klik na vztah pro výběr, zobrazení koncových uzlů a obrácení/odstranění v inspektoru | MM-UX-03 | Nutné pro kontext „Vztah mezi uzly“ v inspektoru; bez změny formátu `.mmind` (`Relation(From, To)`). |

#### Volitelné nápady (mimo tento rozsah – pouze evidováno do roadmapy)

- Mini-mapa (přehledové okénko v rohu pro velmi rozsáhlé mapy).
- Zálohování lokálního `workspace.json` v Backup V2 (vyžadovalo by rozšíření druhého cíle obnovy podobně jako `kalendar.workspace`; v RH-081 ponecháno mimo Backup V2 pro nulový dopad na existující zálohy 0.1.0).
- Obdélníkový výběr myší tažením (`Shift+tah` marquee) – pokud uživatel neschválí výslovně, zůstane volitelným nápadem (mnohonásobný výběr `Ctrl+klik` a `Ctrl+A` zůstává zachován).
- Rychlá plovoucí paleta formátování nad vybraným uzlem (v RH-081 vše pokrývá kontextový inspektor + horní lišta, aby se plátno nezaplnilo překryvy).
- Popisky a styly čar na vztahových hranách (vyžadovalo by rozšíření formátu `.mmind`).

### 0.4 Rozsah testování, časový odhad a podmínky vydání

- **Testovací data:**
  - Existující dokumenty uložené v Mastermind `0.1.0` (formát 1 i 2, včetně obrázků PNG/JPEG, motivů, vztahů a více listů).
  - Běžná mapa 20–50 uzlů (včetně dlouhého textu, obrázku, odznaků a různě vysokých uzlů pro ověření zarovnání organizačního diagramu).
  - Rozsáhlejší mapa ~200 uzlů (kontrola čitelnosti hierarchie a odezvy při přepínání struktur a zoomu).
- **Cílené ověření (MM-UX-07):**
  - Automatizovaná cílená sada `--mastermind` (rozšířená o nové panely, kontexty inspektoru, galerie, soustředěný režim, mřížku mimo PNG/PDF export, `workspace.json` persistenci po restartu, zarovnání organizačního diagramu a konzistenci struktur) a stávající `--mastermind-backup` (kompatibilita Backup V2).
  - Povinná vizuální kontrola skutečných snímků podle [MODULE_DESIGN_GUIDELINES.md](MODULE_DESIGN_GUIDELINES.md): Light i Dark motiv, minimální okno `840 × 600`, otevřený i zavřený inspektor, soustředěný režim, galerie struktur/motivů a všechny 4 struktury.
  - Očekávaný čas testovacích běhů: **≤ 5 minut** (v rámci limitu 10 minut/blok; bez plošné regrese a bez dlouhých benchmarků).
- **Izolovaný kandidát:** Release Windows x64 v `artifacts/mm-ux/candidate` (se samostatným profilem `artifacts/mm-ux/data`, bez zásahu do `artifacts/current` ani ostrých dat).
- **Podmínky vydání:** splnění akceptačních kritérií níže, autorský verdikt GO/NO-GO, návrh verzí (očekávaně **Mastermind `0.2.0`** MINOR; Shell a ostatní komponenty beze změny, pokud nevznikne produkční změna mimo Mastermind), závěrečný souhlas uživatele před merge do `main` a publikací do `artifacts/current`.

### 0.5 Akceptační kritéria

1. Všechny funkce Mastermind `0.1.0` (editace, Undo/Redo, 4 struktury, motivy, obsah uzlů, vztahy, více listů, knihovna, šablony, hledání, zotavení, PNG/PDF export, Backup V2) zůstávají plně funkční a existující soubory `.mmind` z `0.1.0` se otevírají a ukládají beze ztráty dat.
2. Horní nástrojová lišta je kompaktní (≤ 46 log. px), vizuálně sjednocená s Fluent designem v Light i Dark motivu a bez ořezu/přetečení v minimálním okně `840 × 600`.
3. Levý panel Knihovny i pravý inspektor jsou sbalitelné, šířkově nastavitelné, samostatně svisle posuvné (`PanelScroll`) a jejich stav i volba mřížky přežijí restart v `workspace.json`; otevření či zavření panelu nezruší výběr, fokus editoru ani rozpracované změny.
4. Kontextový inspektor zobrazuje jen relevantní vlastnosti pro aktuální výběr (*Plátno*, *1 uzel*, *Více uzlů*, *Vztah*) a umožňuje přímou úpravu obsahu tématu (poznámka, odkaz, ikona, priorita, zaškrtávátko, obrázek) bez povinného modálního dialogu.
5. Výběr struktur i motivů používá vizuální grafické náhledy odpovídající skutečným strukturám a barvám; žádné nové struktury nebyly přidány.
6. Plátno nabízí volitelnou jemnou bodovou mřížku, přehledné ovládání zoomu a listů a soustředěný režim, jehož ukončení přesně obnoví předchozí rozložení; mřížka ani prvky editoru se neobjeví v PNG ani PDF exportu.
7. Organizační diagram má čitelné zarovnání úrovní i u různě vysokých uzlů, jasné oddělení sousedních podstromů a čisté vedení spojnic; všechny 4 struktury jsou vizuálně konzistentní a *Volné rozložení* zachovává ruční pozice.
8. Izolovaný kandidát v `artifacts/mm-ux/candidate` projde cíleným ověřením MM-UX-07 v obou motivech i při `840 × 600`.

---

## 1. Audit aktuální implementace (MM-UX-01)

Audit vychází z kompletní revize zdrojových souborů v `src/Modules/Mastermind/` (`Workspace*.cs`, `Renderer.cs`, `Geometry.cs`, `Viewport.cs`, `Map*.cs`, `Sheets.cs`, `Library.cs`, `Export.cs`, `ManagedMaps.cs`, `MastermindTransfer.cs`) a vizuální kontroly skutečných snímků z `artifacts/mm03/evidence/` (`MM03-kandidat-editor.png`, `Mind.png`, `Tree.png`, `Organization.png`, `Free.png`, `Minimum.png`, `Obsah.png`).

### 1.1 Rozložení pracovní plochy (`Workspace.cs`)

- **Malý podíl plochy pro mapu:** levý panel má pevných `232 px`, pravý inspektor pevných `266 px` – při okně `1280 px` zabírají boční panely `498 px` (~39 % šířky) a mapa má jen ~61 %.
- **Pevné a nesbalitelné panely:** žádný z panelů nemá dělič (`Splitter`) pro změnu šířky. Levý panel nejde ručně skrýt ani znovu otevřít – skrývá se automaticky a nevratně pod `1040` logických px (`Workspace.cs:62`).
- **Duplicitní dolní lišta:** nad stavovou lištou Shellu leží další 30px pruh `status` (`List 1 • 21 uzlů • Vybráno 1 • 93 %`), který zabírá výšku plátna, nenabízí žádnou interakci a při `840 px` (`Minimum.png`) se text uprostřed ořezává na `List 1 • 21 uzlů`.

### 1.2 Hlavní nástrojová lišta (`Workspace.cs:68-114`)

- **Systémový `ToolStrip` bije do očí v tmavém motivu:** `ToolStripRenderMode.System` vykresluje `ToolStripComboBox` s ostrým bílým rámečkem a bílou rozbalovací šipkou (`MM03-kandidat-editor.png`, `Tree.png`, `Minimum.png`).
- **Plochý a roztříštěný seznam 14 položek:** na jedné řádce vedle sebe stojí `Soubor ▾`, `Uložit`, `↶`, `↷`, `+ Téma`, `+ Podtéma`, `ComboBox (166 px)`, `−`, `+`, `Přizpůsobit`, `Vlastnosti`, `List ▾`, `Motiv ▾`, `Hledat` – bez vizuálního rozlišení globálních dokumentových akcí, kontextové editace a správy pohledu/panelů.
- **Slabá ikonografie a kontrast:** většina tlačítek je čistě textová; `↶`/`↷` mají při vypnutém stavu velmi nízký kontrast na tmavém podkladu; chybí přepínač levého panelu, mřížky a soustředěného režimu; chybí zobrazení procent zoomu u `−`/`+`.
- **Ztráta fokusu při kliknutí:** obsluhy tlačítek plošně volají `Finish()` a `canvas.Focus()` (`Workspace.cs:73`), takže i pouhé skrytí/zobrazení inspektoru ukončí rozpracovanou inline editaci.

### 1.3 Navigace dokumentů, knihovny a listů (`Workspace.Library.cs`, `Workspace.Documents.cs`)

- **Levý panel nevyužívá prostor efektivně:** `ModuleBrandHeader` zabírá `186 px` na výšku, pod ním je dvoudílný `Label title` (`58 px`) a zbytek vyplňuje nativní WinForms `ListBox` s bílým ohraničením v Dark motivu (`MM03-kandidat-editor.png`), bez rychlého filtru a bez přehledu skupin.
- **Plná knihovna je v modálním okně (`ShowLibrary`):** přepínání skupin a správa oblíbených vyžaduje otevření modálního dialogu s nativními `TextBox`/`ComboBox`/`ListBox`.
- **Listy mapy nejsou viditelné na pracovní ploše:** počet listů ani jejich názvy nejsou na plátně patrné; vše je schované v horním rozbalovacím menu `List ▾`.
- **Hledání (`Ctrl+F`) blokuje plátno modálním dialogem:** po výběru nálezu se dialog zavře, nelze plynule krokovat výsledky (`Další` / `Předchozí`) při viditelné mapě.

### 1.4 Kontextový inspektor (`Workspace.Inspector.cs`)

- **Chybí skutečná kontextovost:** všech 19 řádků je v jedné dlouhé ploché tabulce bez nadpisů sekcí a bez rozbalovacích/oddělených bloků:
  - Při výběru plátna (`0` uzlů) zůstává viditelných 17 zašedlých ovládacích prvků uzlu.
  - Při výběru `1` uzlu zůstává viditelné zašedlé tlačítko `Přidat / odstranit vztah` a volba pozadí `Plátno` je promíchaná mezi vlastnostmi tématu.
  - Při výběru `2+` uzlů zůstává zašedlé `Obsah tématu…` i volba `Plátno`.
  - Kontext **Vztah mezi uzly** vůbec neexistuje (vztah nelze na plátně vybrat).
- **Obsah uzlu schovaný v modálním okně (`Obsah.png`):** poznámka, odkaz, ikona, priorita, zaškrtávátko i obrázek vyžadují modální okno s bílými neostylovanými `ComboBox`y v tmavém motivu.
- **Vady ovládacích prvků a scrollu (porušení RH-080):**
  - `inspector` nepoužívá `PanelScroll.Attach` ani `PanelScroll.ApplyTheme` → v Dark motivu má světlý systémový posuvník a kolečko myši nad `FluentComboBox` nebo `NumericUpDown` mění hodnoty místo posouvání panelu.
  - `NumericUpDown` má v Dark motivu ostrý bílý rámeček a bílé systémové šipky.
  - Barevné vzorníky (`Swatch`) nemají žádný okraj (`BorderSize = 0`) → ve světlém motivu (`Mind.png`) splývají `#FFFFFF` a `#F6F8FC` s pozadím panelu.
  - Volby `Tučně`, `Kurzíva`, `Zalamovat` zabírají 3 plné řádky s prázdným levým sloupcem.

### 1.5 Plátno a jeho ovládání (`Workspace.Input.cs`, `Viewport.cs`, `Renderer.cs`)

- **Chybí bodová mřížka:** jednolitá plocha nepomáhá s vizuální orientací při posouvání ani ve *Volném rozložení*.
- **Nedostatečná zpětná vazba:** chybí změna kurzoru (najetí na uzel / sbalení / tažení plátna), chybí hover stav uzlu a při přetažení větve nad jiný uzel (`Attach`) neexistuje vizuální náhled cíle.
- **Skrytá možnost sbalení větve myší:** indikátor `+` se vykresluje jen u již sbaleného uzlu (`Renderer.cs:119`), u rozbaleného uzlu s dětmi žádný nenápadný prvek pro sbalení není.
- **Výběrový rámeček:** tenký 2px rámeček pevné barvy `#3977F2` bez jemné vnější aury má slabý kontrast u tmavě modrých uzlů (`#182E53`, `#385AC9`) a při vícenásobném výběru neodlišuje primární uzel.
- **Násilný reset pohledu při Undo/Redo:** `Travel()` (`Workspace.cs:193`) vždy volá `RefreshMap(true)` → při každém `Ctrl+Z` nebo `Ctrl+Y` se spustí `Fit()` a zničí uživatelovo aktuální přiblížení a pozici!
- **Neostylovaný inline editor textu:** při `F2` / dvojkliku se nad uzlem objeví holý systémový `TextBox` s pevným rámečkem.
- **Zkratky zoomu:** chybí klávesové zkratky `Ctrl++`, `Ctrl+-` a `Ctrl+1` (100 %).

### 1.6 Editace uzlů a vztahů (`Workspace.Input.cs`, `Sheets.cs`)

- **Vztahy nelze vybrat kliknutím:** `Geometry` neposkytuje hit-test na vztahové křivky (`Map.Relations`), takže vztah nelze kliknutím označit, vizuálně zvýraznit ani smazat klávesou `Del` – uživatel musí složitě `Ctrl+klikem` označit oba koncové uzly a znovu kliknout na `Přidat / odstranit vztah`.
- **Odkaz v uzlu:** je přístupný jen přes pravé tlačítko myši na plátně; v inspektoru přímé tlačítko pro otevření odkazu chybí.

### 1.7 Výběr struktur a motivů (`Workspace.cs`, `Workspace.Library.cs`, `MapTheme.cs`)

- **Struktury:** pouze 4 textové položky v `ToolStripComboBox` bez jakéhokoli schématu.
- **Motivy:** pouze textový seznam v `ToolStripDropDownButton` bez barevného náhledu; vlastní uložený motiv nejde z UI smazat.

### 1.8 Organizační diagram a konzistence struktur (`Geometry.cs`, `Renderer.cs`, `Organization.png`)

- **Slévání sousedních podstromů:** `Geometry.cs:101` používá jednotné `gap = 18` pro sourozence i pro sousední větve. V `Organization.png` mají listy `Návrat` (pod *Trasa*) a `Batoh` (pod *Výbava*) přesně stejný 18px rozestup jako listy téhož rodiče, takže podstromy opticky splývají v jednu řadu (obdobně v `Mind.png` a `Tree.png`).
- **Rozpad zarovnání úrovní u různě vysokých uzlů:** řádek `Geometry.cs:136` počítá pozici dítěte relativně ke spodní hraně jeho bezprostředního rodiče (`r.Bottom + 54 + size.Height / 2`). Pokud jeden uzel na 1. úrovni obsahuje obrázek (`+108 px`) nebo více řádků textu, jeho děti spadnou výrazně níže než děti vedlejšího uzlu téže úrovně.
- **Nevhodné spojnice v organizačním diagramu:** výchozí styl `Link.Curve` kreslí v `Organization.png` široce roztažené měkké křivky shlukující se v jediném bodě pod kořenem téměř vodorovně přes celou šířku mapy. Navíc u `Link.Elbow` (`Renderer.cs:22-24`) se poloha sběrnice počítá jako `mid = (from + to) / 2` zvlášť pro každé dítě – při různě velkých dětech se lomené čáry nesetkají na jedné rovné sběrnici (platí pro `Organization`, `Tree` i `Mind`).

### 1.9 Chování při změně velikosti okna (`Workspace.cs:61-62`, `Minimum.png`)

- Minimální velikost okna Shellu je `840 × 600` (`MainForm.cs:92`).
- Pod `1040 px` zmizí levý panel bez možnosti ho dočasně otevřít; pravý inspektor naopak zůstává otevřený i v `840 × 600` a ukrajuje třetinu okna.
- Při ručním přiblížení (`autoFit = false`) změna velikosti okna nebo otevření panelu neposouvá střed pohledu s novým středem plátna.

### 1.10 Světlý a tmavý motiv

- **Dark motiv:** bílé hrany a šipka `ToolStripComboBox`, ostrý bílý rámeček `ListBox`, bílé šipky `NumericUpDown`, světlý posuvník inspektoru, bílé nativní `ComboBox`y v modálních dialozích (`Obsah.png`).
- **Light motiv:** bílé vzorníky barev bez okraje splývají s panelem (`Mind.png`).
- Poznámka k `WorkspaceBackdrop`: na rozdíl od seznamových modulů má Mastermind kreslící plátno s vlastní barvou listu `Document.Background` (často světlou nebo vlastní z motivu) a nově s jemnou bodovou mřížkou. Vykreslování dekoračního `WorkspaceBackdrop` přes mapu by snižovalo čitelnost obsahu; modulová identita zůstává v `ModuleBrandHeader` (příp. kompaktní značce při sbaleném levém panelu) a v akcentu `ModuleIdentity.For("Mastermind")`.

### 1.11 Použitelnost existujících společných komponent a infrastruktury

Všechny potřebné stavební kameny již existují bez nutnosti přidávat externí závislosti:

| Existující komponenta / infrastruktura | Zdroj | Použití v MM-UX |
| --- | --- | --- |
| `ControlTokens.For(dark)` + `ModuleIdentity.For("Mastermind")` | `RadimHub.Controls`, `VisualIdentity` | Jednotné neutrální povrchy, okraje, texty a akcent v obou motivech |
| `RatioSplitContainer` | `src/Shared/Controls/RatioSplitContainer.cs` | Nastavitelné oddělení levého panelu i pravého inspektoru s klávesnicí, dvojklikem na výchozí poměr a zachováním uživatelské preference při dočasném zúžení okna |
| `PanelScroll.Attach` + `PanelScroll.ApplyTheme` | `src/Shared/Controls/PanelScroll.cs` | Nezávislé svislé posouvání obou bočních panelů, ochrana kolečka nad `ComboBox`/`NumericUpDown`, tmavý/světlý posuvník, zachování pozice (RH-080) |
| `FluentButton`, `FluentSplitButton`, `FluentComboBox`, `FluentTextBox`, `FluentToggle`, `FluentCheckBox`, `FluentSlider` | `src/Shared/Controls/` | Jednotný vzhled horní lišty, kontextového inspektoru, levého panelu a dialogů |
| `ModuleBrandHeader` / `ModuleArtworkDrawing` | `RadimHub.Controls`, `VisualIdentity` | Zachování modulové identity Mastermindu (kompaktní hlavička v levém panelu / ikona) |
| `RadimHub.Storage.DocumentFile` + `LocalStoragePath.Require` + `enterWriter` | `RadimHub.Storage`, `RadimHub.Restore` (vzor `CalendarLayoutStore`) | Bezpečné atomické uložení `Modules/Mastermind/workspace.json` (schéma 1) mimo `managed/maps` bez zásahu do Backup V2 |

---

## 2. Návrh výsledného rozhraní

Hlavní principy inspirované Xmindem a sladěné s RadimNexusem:

1. **Plátno je král:** výchozí rozložení dává mapě maximum místa; oba boční panely jsou na jeden klik sbalitelné, šířkově nastavitelné a v soustředěném režimu mizí všechny obslužné panely.
2. **Jedna kompaktní horní lišta (44 log. px), žádný ribbon:** čisté rozdělení na 4 vizuální zóny – *Dokument* vlevo, *Tvorba a struktura* uprostřed, *Zobrazení a panely* vpravo.
3. **Skutečně kontextový pravý inspektor:** zobrazuje pouze vlastnosti platné pro aktuální výběr (*Plátno*, *Téma*, *Více témat*, *Vztah*), tematicky členěné a s přímou editací obsahu tématu bez modálního okna.
4. **Spodní okraj plátna bez zbytečné duplicity:** pasivní 30px stavovou lištu nahradí kompaktní **lišta listů** vlevo dole (`[List 1] [List 2] [+]`) a nenápadná **plovoucí kapsle přiblížení** vpravo dole (`[−] [100 % ▾] [+] [⊡]`), doplněná krátkou nenápadnou stavovou informací jen při potřebě (např. uložení zotavovací kopie).
5. **Žádný bílý nativní prvek v tmavém motivu:** všechny lišty, rozbalovací panely, pole, seznamy i posuvníky respektují `ControlTokens.For(dark)` a `PanelScroll.ApplyTheme`.

### 2.1 Wireframe 1 – Standardní pracovní plocha (výchozí otevření, žádný uzel vybraný nebo sbalený inspektor)

```text
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ Shell Header: [RadimNexus]  [Domů]  [◇ Mastermind ×]                          [Úlohy][⚙][ℹ]  │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ [☰] [Soubor ▾] [💾] │ [↶][↷] │ [+ Téma][+ Podtéma][↗ Vztah] │ [⊞ Struktura ▾][🎨 Motiv ▾] │ [🔍][⋮⋮][⛶][◧] │
├──────────────────┬────────────────────────────────────────────────────────────────────────────┤
│ ◇ Mastermind     │  ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·     │
│ ● Projekt.mmind  │                                                                            │
│ Spravovaná mapa  │                  ┌─────────┐                                               │
│ ──────────────── │               ╭──┤  Výbava │                                               │
│ [🔍 Filtr map… ] │               │  └─────────┘          ┌─────────┐                          │
│ [Vše ▾]          │       ┌───────┴─────────┐          ╭──┤  Trasa  │                          │
│  ★ Projekt       │       │  Víkend v horách├──────────┤  └─────────┘                          │
│  ★ Nápady 2026   │       └───────┬─────────┘          │  ┌──────────┐                         │
│    Porada Q4     │               │  ┌──────────┐      ╰──┤ Ubytování│                         │
│    Plán webu     │               ╰──┤  Doprava │         └──────────┘                         │
│                  │                  └──────────┘                                              │
│                  │  ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·     │
│ ──────────────── │                                                                            │
│ [Správa knihovny]│  [List 1] [Harmonogram] [+]                          [−][ 95 % ▾ ][+][⊡]   │
├──────────────────┴────────────────────────────────────────────────────────────────────────────┤
│ Shell Status: ● Připraveno                                     Mastermind · v0.2.0   Úlohy: 0 │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

Poznámky k rozložení:
- `[☰]` přepíná levý panel Knihovny (`Ctrl+B`); `[◧]` přepíná pravý kontextový inspektor (`Ctrl+I`); `[⋮⋮]` přepíná jemnou bodovou mřížku (`Ctrl+G`); `[⛶]` spouští soustředěný režim (`F11` / `Ctrl+Shift+F`).
- Levý panel používá kompaktní hlavičku (značka Mastermind + název aktivní mapy se stavem `●` a štítkem *Spravovaná mapa* / *Mimo zálohu*), rychlý filtr + výběr skupiny přímo v panelu a vlastní vykreslený/ostylovaný seznam map bez ostrého bílého rámečku. Tlačítko `Správa knihovny…` otevírá plný dialog (přejmenování skupiny, hvězdička, odebrání z knihovny) – přičemž oblíbené a filtrování fungují přímo v levém panelu.
- Mezi levým panelem a plátnem i mezi plátnem a pravým inspektorem jsou tenké nastavitelné děliče (`RatioSplitContainer`, 6 log. px, zvýraznění při hoveru/fokusu).

### 2.2 Wireframe 2 – Pracovní plocha s vybraným uzlem (inspektor otevřený vpravo)

```text
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ [☰] [Soubor ▾] [💾] │ [↶][↷] │ [+ Téma][+ Podtéma][↗ Vztah] │ [⊞ Struktura ▾][🎨 Motiv ▾] │ [🔍][⋮⋮][⛶][◧●]│
├──────────────────────────────────────────────────────────────┬────────────────────────────────┤
│  ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·       │ Téma                        [×]│
│                                                              │ ────────────────────────────── │
│                         ╔══════════════╗                     │ ▾ Vzhled uzlu                  │
│                      ╭──╢   Trasa  ★   ╟─(−)                 │   Tvar       [Zaoblený      ▾] │
│                      │  ╚══════════════╝  ├── Výchozí bod    │   Výplň      [■ #385AC9] 100%  │
│  ┌────────────────┐  │                    ├── Rozhledna      │   Obrys      [■ #CDD9E7]  0px  │
│  │ Víkend v horách├──┤                    └── Návrat         │   Čára       [Plná          ▾] │
│  └────────────────┘  │  ┌──────────────┐                     │ ▾ Písmo a text                 │
│                      ╰──┤  Ubytování   ├── Rezervace         │   Písmo      [Segoe UI      ▾] │
│                         └──────────────┘                     │   Velikost   [18  ▾] [■ #FFF]  │
│                                                              │   Formát     [B][I] [equiv▾]  │
│                                                              │   Zalamovat  [●──] Odsaz. [14] │
│  (levý panel sbalený → mapa má ~75 % šířky)                  │ ▾ Spojnice                     │
│                                                              │   Tvar       [Křivka        ▾] │
│                                                              │   Linka      [■ #385AC9]  3px  │
│                                                              │ ▾ Obsah tématu                 │
│  [List 1] [Harmonogram] [+]               [−][100 % ▾][+][⊡] │   Ikona/Prio [★ ▾] [P1 ▾][☑ ▾] │
└──────────────────────────────────────────────────────────────┴────────────────────────────────┘
```

- Vybraný uzel má kontrastní akcentní obrys s jemnou vnější aurou a při najetí/výběru zobrazí na vnějším okraji malé kruhové tlačítko `(−)` pro sbalení větve (u sbalené větve `(+)` s počtem skrytých uzlů nebo symbolem `+`).
- Při přetažení uzlu nad jiný uzel se cílový uzel zvýrazní přerušovaným akcentním obrysem a jemnou výplní, takže uživatel jasně vidí, že puštěním připojí větev k cíli.

### 2.3 Wireframe 3 – Otevřený kontextový inspektor (4 stavy podle výběru)

Inspektor má pevnou hlavičku (název kontextu + tlačítko zavření `[×]`) a samostatně svisle posuvné tělo (`PanelScroll.Attach` + `PanelScroll.ApplyTheme`). Sekce jsou tematicky seskupeny a rozlišují přesně 4 kontexty:

```text
┌─ A) Dokument a plátno (0 uzlů) ──┐  ┌─ B) Jeden uzel (Téma) ───────────┐
│ Plátno a list                 [×]│  │ Téma                          [×]│
│ ──────────────────────────────── │  │ ──────────────────────────────── │
│ ▾ Struktura listu                │  │ ▾ Vzhled uzlu                    │
│   [⊞] [⫦] [⊤] [◌] (2×2 galerie) │  │   Tvar        [Zaoblený       ▾] │
│ ▾ Motiv                          │  │   Výplň       [■ #385AC9] [100%] │
│   [Modrý][Lesní][Noční] (+vlast.)│  │   Obrys       [■ #CDD9E7] [0 px] │
│   [Uložit současný styl…]        │  │   Čára        [Plná           ▾] │
│ ▾ Pozadí a plocha                │  │ ▾ Písmo a text                   │
│   Pozadí plátna [■ #F6F8FC]      │  │   Písmo       [Segoe UI       ▾] │
│   Bodová mřížka         [●──]    │  │   Velikost    [18] [■ #FFFFFF]   │
│ ▾ Informace o listu              │  │   Styl        [B] [I] [⫶ Zarov.▾]│
│   List 1 · 21 uzlů · 2 vztahy    │  │   Zalamovat   [●──] Odsaz. [14]  │
└──────────────────────────────────┘  │ ▾ Spojnice                       │
                                      │   Typ         [Křivka         ▾] │
┌─ C) Více uzlů (2+ uzly) ─────────┐  │   Barva / síla[■ #385AC9] [3 px] │
│ Výběr · 4 uzly                [×]│  │ ▾ Obsah tématu (přímo zde!)      │
│ ──────────────────────────────── │  │   Ikona       [★ Hvězda       ▾] │
│ [↗ Přidat / odebrat vztah] (jen 2)│  │   Priorita    [P1 ▾] Stav [☑ ▾]  │
│ [Sbalit / rozbalit větve]        │  │   Poznámka    [víceřádkové pole] │
│ ▾ Společný vzhled                │  │   Odkaz       [https://…  ] [↗]│
│   Tvar, Výplň, Krytí, Obrys, Čára│  │   Obrázek     [náhled] [Vložit][×]│
│ ▾ Společné písmo                 │  └──────────────────────────────────┘
│   Písmo, Velikost, Barva, B/I, … │
│ ▾ Společné spojnice              │  ┌─ D) Vztah mezi uzly ─────────────┐
│   Typ, Barva, Síla               │  │ Vztah                         [×]│
│ (Pozn.: Obsah a Pozadí skryty)   │  │ ──────────────────────────────── │
└──────────────────────────────────┘  │   Od:  Trasa                     │
                                      │   Do:  Rozpočet                  │
                                      │ ──────────────────────────────── │
                                      │   [⇄ Prohodit směr]              │
                                      │   [🗑 Odstranit vztah]     (Del)  │
                                      │                                  │
                                      │   (Vztah lze vybrat klikem na    │
                                      │    přerušovanou čáru na plátně)  │
                                      └──────────────────────────────────┘
```

Klíčové zásady inspektoru:
- **Žádné skryté/zbytečně zašedlé sekce:** při výběru plátna se nezobrazují uzlové vlastnosti; při výběru uzlů se nezobrazuje barva pozadí plátna; při výběru vztahu se zobrazuje čistě kontext vztahu.
- **Konzistentní barevné vzorníky:** každý vzorník má 1px kontrastní rámeček (`ControlTokens.Border`), náhledový čtverec barvy + čitelný hex kód (nikdy nesplývá v Light ani Dark motivu).
- **Přímá editace poznámky/odkazu bez modálního okna:** změna poznámky nebo odkazu se uloží do `History` při opuštění pole (`Leave`) nebo tlačítkem/Enterem (aby každý úhoz nevytvářel samostatný krok Undo, ale zároveň rozpracovaný text přežil zavření panelu!). Stejná validace velikosti dokumentu (`MapFile.CheckContentSize`) jako dosud.
- **Vztahy:** kliknutím na přerušovanou křivku vztahu (vzdálenost ≤ 7 log. px od křivky) se vybere vztah (zvýrazní se silnější akcentní čarou + koncovými body) a inspektor přepne na kontext *Vztah*. Klávesa `Del` nebo tlačítko `Odstranit vztah` vztah odstraní (přes `History`, plně vrátitelné přes `Ctrl+Z`).

### 2.4 Wireframe 4 – Vizuální galerie struktur a motivů

Obě galerie se otevírají jako lehké vyskakovací panely z horní nástrojové lišty (`[⊞ Struktura ▾]` a `[🎨 Motiv ▾]`) a ve zkrácené podobě jsou dostupné přímo v inspektoru v kontextu *Dokument a plátno*.

```text
┌─ Galerie struktur (popup z lišty) ──────────────────┐
│  Struktura aktivního listu                          │
│  ┌──────────────────────┐  ┌──────────────────────┐ │
│  │  ○── ╔═══╗ ──○       │  │       ┌── ○          │ │
│  │  ○── ╚═══╝ ──○       │  │  ╔═══╗├── ○          │ │
│  │                      │  │  ╚═══╝└── ○          │ │
│  │  ● Myšlenková mapa   │  │    Logický strom     │ │
│  └──────────────────────┘  └──────────────────────┘ │
│  ┌──────────────────────┐  ┌──────────────────────┐ │
│  │       ╔═══╗          │  │  ╔═══╗      ○        │ │
│  │     ┌───┼───┐        │  │  ╚═══╝               │ │
│  │     ○   ○   ○        │  │     ○         ○      │ │
│  │  Organizační diagram │  │    Volné rozložení   │ │
│  └──────────────────────┘  └──────────────────────┘ │
└─────────────────────────────────────────────────────┘

┌─ Galerie motivů (popup z lišty) ────────────────────┐
│  Tovární motivy                                     │
│  ┌──────────────┐ ┌──────────────┐ ┌──────────────┐ │
│  │ ░░░░░░░░░░░░ │ │ ▒▒▒▒▒▒▒▒▒▒▒▒ │ │ ▓▓▓▓▓▓▓▓▓▓▓▓ │ │
│  │  [█]─[■]─[□] │ │  [█]─[■]─[□] │ │  [█]─[■]─[□] │ │
│  │ ● Modrý      │ │   Lesní      │ │   Noční      │ │
│  └──────────────┘ └──────────────┘ └──────────────┘ │
│  Vlastní motivy                                     │
│  ┌──────────────┐                                   │
│  │ ░░░░░░░░░░░░ │                                   │
│  │  [█]─[■]─[□] │  [×]                              │
│  │   Prezentace │                                   │
│  └──────────────┘                                   │
│  ────────────────────────────────────────────────── │
│  [+ Uložit současný vzhled jako vlastní motiv…]     │
└─────────────────────────────────────────────────────┘
```

- Každá dlaždice struktury je vektorově vykreslena (Skia/GDI+) tak, aby věrně ukázala směr rozložení (symetricky vlevo/vpravo, doprava, shora dolů se sběrnicí, volně rozmístěné uzly), s akcentním rámečkem aktivní volby a klávesovou navigací.
- Každá karta motivu vykreslí miniaturní náhled ze skutečných barev `MapTheme` (`Background`, `Root.Fill/Ink/Shape`, `Main.Fill/Line`, `Topic.Fill/Border/Ink`), takže uživatel předem vidí skutečný vzhled motivu.
- Pravidla přepínání struktur (`Geometry.Switch` vč. zachování `Manual` pro `Free`) a aplikace motivu (`MapTheme.Apply` s Undo krokem) zůstávají 100 % zachována.

### 2.5 Wireframe 5 – Soustředěný režim (Focus Mode)

```text
┌───────────────────────────────────────────────────────────────────────────────────────────────┐
│ Shell Header: [RadimNexus]  [Domů]  [◇ Mastermind ×]                          [Úlohy][⚙][ℹ]  │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│  ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·  [ ⛶ Ukončit soustředění  Esc ]│
│                                                                                               │
│                       ┌─────────┐                       ┌─────────┐                           │
│                    ╭──┤  Výbava │                    ╭──┤  Trasa  │                           │
│                    │  └─────────┘                    │  └─────────┘                           │
│            ┌───────┴─────────────┐                   │                                        │
│            │   Víkend v horách   ├───────────────────┤                                        │
│            └───────┬─────────────┘                   │  ┌──────────┐                          │
│                    │  ┌──────────┐                   ╰──┤ Ubytování│                          │
│                    ╰──┤  Doprava │                      └──────────┘                          │
│                       └──────────┘                                                            │
│                                                                                               │
│  ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·   ·    │
│  [List 1] [Harmonogram]                                                  [−][100 % ▾][+][⊡]   │
├───────────────────────────────────────────────────────────────────────────────────────────────┤
│ Shell Status: ● Připraveno                                     Mastermind · v0.2.0   Úlohy: 0 │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

- **Co se skryje:** levý panel Knihovny, pravý kontextový inspektor a hlavní horní nástrojová lišta.
- **Co zůstane k dispozici:**
  - 100 % šířky i výšky pracovní plochy modulu pro plátno.
  - Nenápadná poloprůhledná kapsle vpravo nahoře `[⛶ Ukončit soustředění · F11]` (nebo `Esc`, pokud zrovna neprobíhá inline editace textu).
  - Kompaktní přepínání listů vlevo dole (jen pokud má mapa ≥ 2 listy) a nenápadná kapsle zoomu vpravo dole.
  - Kompletní sada klávesových zkratek (`Tab`, `Enter`, `F2`, `Del`, `Space`, `Ctrl+Z/Y`, `Ctrl+S`, `Ctrl+0/+/-`, `Ctrl+F`, kontextové menu pravým tlačítkem).
- **Návrat:** `F11`, `Ctrl+Shift+F`, klik na kapsli nebo `Esc` (mimo inline editaci) přesně obnoví předchozí stav obou panelů (`libraryOpen`, `inspectorOpen` i jejich šířky) a zachová výběr, pohled i rozpracované změny. Soustředěný režim se neukládá do `workspace.json`, takže po restartu se aplikace vždy otevře ve standardním rozložení.

### 2.6 Hierarchie ovládacích prvků a přechody mezi pracovními režimy

#### Mapování horní nástrojové lišty (44 log. px)

| Zóna | Prvky | Chování při zúžení (`840–1020 px`) | Zkratky |
| --- | --- | --- | --- |
| **1. Panel & Dokument** (vlevo) | `[☰]` Knihovna · `[Soubor ▾]` (Nová, Šablony, Otevřít, Knihovna…, Uložit, Uložit jako…, Export PNG, Export PDF) · `[💾]` Uložit | Zůstává plně viditelné (tlačítko Uložit jen ikona) | `Ctrl+B`, `Ctrl+N`, `Ctrl+O`, `Ctrl+S`, `Ctrl+Shift+S` |
| **2. Historie** | `[↶]` Zpět · `[↷]` Znovu | Vždy viditelné jako kompaktní ikony | `Ctrl+Z`, `Ctrl+Y` / `Ctrl+Shift+Z` |
| **3. Tvorba & Vzhled mapy** (střed) | `[+ Téma]` · `[+ Podtéma]` · `[↗]` Vztah (aktivní při výběru 2 uzlů) · `[⊞ Struktura ▾]` · `[🎨 Motiv ▾]` | Pod `1020 px` se textové popisky zkrátí na kompaktní ikony s tooltipem; nic nepřetéká | `Enter`, `Tab`/`Ins`, kontext. menu |
| **4. Pohled & Panely** (vpravo) | `[🔍]` Hledat · `[⋮⋮]` Mřížka · `[⛶]` Soustředěný režim · `[◧]` Inspektor | Kompaktní ikonová tlačítka zarovnaná vpravo s akcentním stavem pro aktivní volby | `Ctrl+F`, `Ctrl+G`, `F11` / `Ctrl+Shift+F`, `Ctrl+I` |

#### Přechody mezi pracovními režimy

```mermaid
stateDiagram-v2
    [*] --> Standardni: Otevření Mastermindu (načte workspace.json)
    Standardni --> UzkeOkno: Šířka < 1040 px (dočasně skryje 1 panel bez přepsání preference)
    UzkeOkno --> Standardni: Zvětšení okna >= 1040 px (obnoví preferenci)
    Standardni --> Soustredeny: F11 / Ctrl+Shift+F / tlačítko [⛶]
    UzkeOkno --> Soustredeny: F11 / Ctrl+Shift+F / tlačítko [⛶]
    Soustredeny --> Standardni: F11 / Esc / tlačítko Ukončit (obnoví předchozí stav panelů)
    Standardni --> InlineEditace: F2 / Dvojklik / Tab / Enter
    Soustredeny --> InlineEditace: F2 / Dvojklik / Tab / Enter
    InlineEditace --> Standardni: Enter (potvrdit) / Esc (zrušit)
    InlineEditace --> Soustredeny: Enter / Esc (pokud spuštěno ze soustředěného režimu)
```

Pravidla koexistence panelů v úzkém okně (`840 × 600`):
- Minimální šířka plátna je vždy nejméně **`380` log. px**.
- Pokud se nevejdou oba otevřené panely + plátno (typicky pod ~1040 px), otevření jednoho panelu dočasně skryje druhý panel (vzájemně exkluzivní režim pro úzké okno), aniž by se přepsala uložená uživatelská preference v `workspace.json`. Po rozšíření okna se preference automaticky obnoví.

---

## 3. Technický plán bloků MM-UX-02 až MM-UX-07

| Blok | Rozsah a klíčové soubory | Ověření v bloku |
| --- | --- | --- |
| **MM-UX-02** | `Workspace.Toolbar.cs` (nový vlastní Fluent panel lišty s vektorovými ikonami, tooltipy, zkratkami a zkrácením na 840 px), náhrada `ToolStrip` v `Workspace.cs`, sjednocení dialogů na `FluentTextBox`/`FluentComboBox`. | Build + cílený UI test nástrojové lišty (840 px i široké okno, Dark/Light). |
| **MM-UX-03** | `WorkspaceLayout.cs` + `WorkspaceLayoutStore.cs` (`workspace.json` přes `RadimHub.Storage.DocumentFile`), vnořený `RatioSplitContainer` pro levý a pravý panel, `PanelScroll.Attach`/`ApplyTheme`, `Workspace.Inspector.cs` přepsán na 4 skutečné kontexty včetně přímé editace obsahu uzlu a hit-testu/výběru vztahů (`Geometry.HitRelation`), modernizovaný levý panel Knihovny s filtrem a skupinami. Zachování výběru/fokusu/inline editoru při přepínání panelů. | Build + cílené testy všech 4 kontextů inspektoru, persistence `workspace.json` po restartu, ochrana před poškozeným `workspace.json` a zachování výběru/fokusu. |
| **MM-UX-04** | `StructureGallery.cs` (2×2 vektorový náhled 4 struktur) + `ThemeGallery.cs` (karty motivů se skutečnými barvami `MapTheme`, uložení a smazání vlastního motivu); napojení na horní lištu i kontext *Plátno* v inspektoru. | Build + cílené testy přepínání struktur/motivů + vizuální snímky obou galerií v Dark/Light. |
| **MM-UX-05** | Volitelná bodová mřížka v `Workspace.cs`/`Renderer.cs` (výhradně přes editační parametr – `Export.Write` ji nikdy nepředává), spodní lišta listů + plovoucí zoom ovladač, inline vyhledávací lišta `Ctrl+F`, vylepšený výběr + hover + cíl přetažení + sbalovací tlačítko `(−)`/`(+)`, oprava `Undo`/`Redo` bez násilného `Fit()`, soustředěný režim (`F11`/`Ctrl+Shift+F`/`Esc`). | Build + cílené testy soustředěného režimu, mřížky (a ověření její nepřítomnosti v PNG/PDF), listů, hledání a zoomu. |
| **MM-UX-06** | `Geometry.cs` + `Renderer.cs`: organizační diagram (zarovnání úrovní u různě vysokých uzlů, odlišení rozestupu sourozenců `siblingGap` a větví `branchGap`, sdílená vodorovná sběrnice spojnic), konzistentní `branchGap` a sdílená sběrnice u `Mind` a `Tree`, beze změny ručních pozic `Manual` ve `Free`. | Build + unit/geometrické testy zarovnání a rozestupů + vizuální kontrola všech 4 struktur (vč. 25 uzlů s obrázky a 200 uzlů). |
| **MM-UX-07** | Kompletní cílená kvalifikace všech 11 bodů zadání (dokumenty 0.1.0, 20–50 a ~200 uzlů, restart s `workspace.json`, export PNG/PDF, Dark/Light, `840 × 600`, `--mastermind-backup`), izolovaný Windows x64 kandidát v `artifacts/mm-ux/candidate`, návrh verzí a autorský verdikt GO/NO-GO. | `--mastermind` + `--mastermind-backup` + ověření publikovaného kandidáta + snímky. |

### Dopad na `workspace.json` a Backup V2

- `Modules/Mastermind/workspace.json` (schéma 1) leží přímo ve složce modulu vedle `recovery.mmind` a `managed/`, **nikoli** uvnitř `managed/maps/`.
- Důvod: `MastermindTransfer` přísně validuje, že v `managed/maps/` jsou výhradně `library.json` a `*.mmind`. Tím zůstává archiv Backup V2 v1, selektivní obnova i všechny testy `MastermindBackupTests` 100 % nezměněné a kompatibilní s Mastermind `0.1.0`.
- Při nečitelném nebo poškozeném `workspace.json` se použije výchozí rozložení a zápis do souboru se zablokuje bez přepsání (stejná ochrana jako `CalendarLayoutStore`).

---

## 4. Průběžný stav realizace

### MM-UX-07 · Ověření, izolovaný kandidát a závěrečný report (hotovo · 17. 12. 2026)

#### Provedená cílená ověření (všech 11 bodů zadání + 3 doplňující podmínky)

- **`--mastermind` (`tests/RadimHub.Tests`, Release):** **PASS 4/4** (`Mastermind model`, `Mastermind layout`, `Mastermind storage`, `Mastermind MM-02 v Shellu`), 0 selhání:
  - Otevření existujícího dokumentu z Mastermind `0.1.0` (formát 1 i formát 2 se všemi prvky MM-02).
  - Vytváření a editace uzlů (inline editor, `Tab`/`Enter`/`Ctrl+A`), `Undo`/`Redo` bez násilného resetu zoomu.
  - Přepínání všech 4 struktur (`Mind`, `Tree`, `Organization`, `Free`) přes geometrii i galerii, zachování ručních pozic `Manual` ve `Free`, nulové překryvy na 25 i 200 uzlech.
  - Organizační diagram: ověřeno zarovnání horní hrany sourozenců i podúrovní při různě vysokých uzlech, rozestup podstromů `BranchGap >= 38` vs. `SiblingGap = 20`, a čistá sdílená sběrnice spojnic.
  - Motivy: aplikace motivu *Lesní* z vizuální galerie, uložení a odstranění vlastního motivu *Můj les* z knihovny s ověřením, že otevřený dokument i uložený soubor `.mmind` zachovají přesný vzhled (`Background` i `Theme`).
  - Kontextový inspektor: ověřeny všechny 4 kontexty (*Plátno a list*, *Téma* s přímou editací poznámky/zaškrtávátka bez modálního dialogu, *Více uzlů*, *Vztah* s hit-testem křivky a akcí *Prohodit směr*).
  - Zachování rozpracovaných změn: potvrzeno zachování rozpracované poznámky v inspektoru při přepnutí inspektoru i zachování aktivního inline editoru textu při `Ctrl+I` a přepnutí do/ze soustředěného režimu (`F11`).
  - Persistence rozložení: ověřeno uložení a obnovení `Modules/Mastermind/workspace.json` (`LibraryOpen`, `InspectorOpen`, `ShowGrid`, šířky panelů) po novém otevření `Workspace` + ochrana proti přepsání poškozeného `workspace.json`.
  - Více listů a inline hledání (`Ctrl+F` → přechod mezi listy bez modálního dialogu).
  - Export PNG/PDF: ověřeno, že zapnutá bodová mřížka ani editační prvky nepronikají do exportovaného PNG (čisté pixely `Document.Background` v okrajové zóně).
- **`--mastermind-backup` (`tests/RadimHub.Tests`, Release):** **PASS 1/1** (`Mastermind Backup V2 v Shellu`, 54,5 s): plná kompatibilita ruční zálohy, odmítnutí poškozených dat, importu a selektivní obnovy do jiného profilu při existenci `workspace.json` mimo `managed/maps`.
- **Vizuální kontrola skutečných snímků (`artifacts/mm-ux/evidence/`):**
  - Zkontrolovány snímky `Mind.png` (Light), `Tree.png` (Dark), `Organization.png` (Light), `Free.png` (Dark), `Large200-Org.png`, `CanvasContext.png` (Dark), `RelationContext.png` (Light), `FocusMode.png` (Dark), `Minimum.png` (`840 × 600` Dark) a `Minimum-Light.png` (`840 × 600` Light).
  - Během vizuální kontroly odhaleny a ihned opraveny 3 drobné vady: řádkování galerie motivů v inspektoru (`TableLayoutPanel` místo `FlowLayoutPanel` – nyní viditelný i motiv *Noční*), zkrácený popisek `Mřížka` bez ořezu a spojitá spodní linka horní nástrojové lišty. Opakovaný běh `--mastermind` po opravách prošel 4/4 a nový `CanvasContext.png` potvrdil čisté vykreslení.
- **Izolovaný vydávací kandidát Windows x64 (`artifacts/mm-ux/candidate`):**
  - Publikováno příkazy:
    ```powershell
    dotnet restore src/RadimHub.Shell -r win-x64 -p:SelfContained=true -p:MastermindCandidate=true -p:RestoreLockedMode=true
    dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true --no-restore -p:MastermindCandidate=true -o artifacts/mm-ux/candidate
    ```
  - Výstup: 528 souborů, 0 chyb, 0 varování; samostatný izolovaný profil v `artifacts/mm-ux/data` (bez zásahu do `artifacts/current` ani ostrých dat).
  - Živý start a ukončení `artifacts/mm-ux/candidate/RadimHub.Shell.exe`: titulek `RadimNexus · Mastermind · izolovaný profil`, čisté ukončení přes `CloseMainWindow` s návratovým kódem `0`, izolovaný profil vytvořen.

#### Návrh verzí pro vydání (po schválení)

- **Mastermind:** `0.1.0` → **`0.2.0`** (`MINOR` – modernizace pracovního prostředí `RH-081`: nová Fluent lišta, kontextový inspektor s přímou editací obsahu a vztahů, nastavitelné sbalitelné panely s `workspace.json`, vizuální galerie struktur a motivů, bodová mřížka, lišta listů, inline vyhledávání, soustředěný režim a vylepšené rozložení organizačního diagramu i spojnic).
- **Ostatní komponenty (včetně Shell `0.13.0`, Controls `0.6.0`, Backup `2.1.0`, Restore `1.1.0`):** **beze změny verze** – všechny změny jsou uzavřené uvnitř `src/Modules/Mastermind/` a testů.

#### Neprovedené testy a známá omezení

- Plošná regrese celého RadimNexusu, dlouhé benchmarky a zátěžové testy nebyly spuštěny podle schváleného rozsahu.
- Fyzické DPI mimo 100 % (125/150/200 % na fyzickém monitoru) a čtečka obrazovky nebyly v tomto běhu ručně ověřeny.
- `workspace.json` je podle schváleného návrhu lokální preference rozložení mimo Backup V2; na novém počítači se začne s výchozím rozložením.
- Na jiném počítači je nutné izolovaného kandidáta znovu publikovat (`artifacts/` se nepřenáší přes Git).
- Ruční praktické vyzkoušení kandidáta v `artifacts/mm-ux/candidate/RadimHub.Shell.exe` provede uživatel.

#### Doplňující ověření před vydáním a oprava rozsáhlého organizačního diagramu (17. 12. 2026)

- **Vizuální ověření PDF exportu:** vykresleny skutečné stránky `Export.pdf` (`1 644 × 769 pt`, 21 uzlů s českou diakritikou, obrázky, odznaky a vztahem) i `Large200-Org.pdf` (`3 971 × 2 003 pt`, 200 uzlů) přes `Windows.Data.Pdf` do `Export-pdf-rendered.png` a `Large200-Org-pdf-rendered.png`. Texty, diakritika, obrázky, odznaky, spojnice i vztahy jsou ostré, bez ořezu a bez bodové mřížky či prvků editoru.
- **Příčina a oprava 4% přiblížení na 200uzlovém organizačním diagramu:** původní čistě horizontální rozložení kladlo ~150 listů 4. úrovně do jediné řady o šířce ~18 400 px při výšce ~450 px (poměr stran 41 : 1), takže `Fit()` zmenšil celou mapu na nečitelných 4 %. V `Geometry.cs` bylo doplněno automatické kompaktní svislé zavěšení hlubších podúrovní (`hangDepth = 2`, resp. `1` nad `4 200 px`), jakmile by čistě horizontální šířka organizačního diagramu překročila `2 400 px`; menší a střední diagramy (např. 21 uzlů) zůstávají v klasickém čistě horizontálním rozložení. `Renderer.cs` pro zavěšené uzly kreslí čistou levou svislou páteř se zaobleným napojením. Výsledek pro 200 uzlů: šířka klesla pod `4 000 px`, `Fit()` stoupl ze **4 % na 30 %** (`Large200-Org.png`) a PDF má čitelný poměr 2 : 1 (`Large200-Org-pdf-rendered.png`).
- **Praktická navigace rozsáhlé mapy (`Workspace.cs`, `Workspace.Input.cs`):** `Ctrl+1` (100 %) a volby zoomu se zaměřují na aktivně vybraný uzel (`CenterOn`), klávesa `Home` skočí na kořen v čitelném měřítku (`Large200-Org-100pct.png`) a šipky na plátně umožňují plynulou směrovou navigaci mezi uzly s automatickým posunem výřezu (`EnsureVisible`).
- **Cílené ověření opravy:** `--mastermind` po opravě prošlo **4/4** (včetně geometrických kontrol 200 uzlů, nulových překryvů, `Bounds.Width <= 4200`, `Ctrl+1`, navigace šipkou a exportu `Large200-Org.pdf`).

#### Vydání Mastermind `0.2.0` (17. 12. 2026)

- **Vydaná verze:** **Mastermind `0.2.0`** (`src/Modules/Mastermind/RadimHub.Mastermind.csproj` a `src/Modules/Mastermind/CHANGELOG.md`, přibaleno v Shellu jako `RadimHub.Changelog.Mastermind`). Shell (`0.13.0`) a všechny ostatní komponenty zůstávají beze změny verze.
- **Pravidla kvality:** do `AGENTS.md` zakotvena odpovědnost agenta za praktickou kvalitu a použitelnost výsledku a samostatné opravy skutečných vad v rámci schváleného rozsahu.
- **Plošná regrese:** vynechána dle schválení uživatele; převzaty úspěšné výsledky `--mastermind-backup` (1/1) a nově ověřené `--mastermind` (4/4) + vizuální ověření PDF exportu a 200uzlového organizačního diagramu.
- **Git a publikace:** merge commit do `main` **`1aa3827`** (`Merge RH-081 / MM-UX – Mastermind 0.2.0`, nad `d8737f4` se zachováním plánu Mastermind 0.3–0.8). Produkční sestavení z `1aa3827` (Release win-x64 framework-dependent bez `.pdb` a bez příznaků kandidáta) zrcadleno přes `robocopy /MIR` do `artifacts/current` (242 souborů, 0 odchylek SHA-256, `Mastermind 0.2.0+1aa3827`, `Shell 0.13.0+1aa3827`). Závěrečný smoke test `--pathfinder-published` nad `artifacts/current/RadimHub.Shell.exe` v izolovaném profilu prošel (`1 passed, 0 failed`, návratový kód `0`, `0` zbývajících procesů). `tests/RadimHub.ImageBatch.Tests/packages.lock.json` zůstala nedotčená.

**Autorský verdikt: GO – vydáno jako Mastermind `0.2.0`.**

### MM-UX-06 · Organizační diagram a vizuální konzistence struktur (hotovo)

- `Geometry.cs` rozlišuje rozestup mezi přímými sourozenci (`SiblingGap = 20`) a sousedními podstromy (`BranchGap = 38`) ve všech automatických strukturách (*Organizační diagram*, *Logický strom*, *Myšlenková mapa*), čímž jasně vizuálně odděluje sousední větve i na 200uzlové mapě.
- V `Structure.Organization` se počítají společné vertikální hladiny úrovní (`levelTops` podle nejvyššího uzlu každé hloubky + `VerticalGap = 64`), takže různě vysoké uzly (obrázek, víceřádkový text, odznaky) nerozbíjejí zarovnání podúrovní.
- `Renderer.cs` počítá společnou sběrnici spojnic na rodiče (`orgBusY` pro `Organization`, `horizBusX` pro `Mind`/`Tree`) se zaoblenými rohy u `Link.Elbow` (`DrawRoundedElbow`) a s vertikálními tečnami u `Link.Curve` v organizačním diagramu bez shlukování pod kořenem.
- Ruční pozice `Manual` ve *Volném rozložení* (`Structure.Free`) a `Offset` zůstávají beze změny.
- Ověřeno: `dotnet build src/Modules/Mastermind -c Release --no-restore` prošlo s 0 chybami a 0 varováními.

### MM-UX-05 · Plátno, mřížka, listy, hledání a soustředěný režim (hotovo)

- `Workspace.CanvasChrome.cs` nahrazuje původní pasivní dolní stavový pruh kompaktní 34px lištou s klikatelnými záložkami listů (dvojklik pro přejmenování, kontextové menu, tlačítko `+`), tlumeným přehledem a ovládáním přiblížení (`− | 100 % ▾ | + | Přizpůsobit`). Nadbytečná položka `List ▾` z horní lišty byla odstraněna.
- Volitelná jemná bodová mřížka se kreslí výhradně v `Renderer.Draw(..., overlay)` při editačním překryvu (`EditorOverlay.ShowGrid`); `Export.Write` předává `overlay = null`, takže mřížka ani prvky editoru nemohou proniknout do PNG/PDF.
- Implementována inline neblokující vyhledávací lišta nad plátnem (`Ctrl+F`, `Enter`/`Shift+Enter`, `Esc`, počítadlo zásahů napříč listy, automatické rozbalení sbalených větví a centrování, `UX-E01`).
- Vylepšena ergonomie plátna: `Mezerník + tah` pro posun odkudkoli (krátký stisk dál sbaluje/rozbaluje větev), stabilizace středu pohledu při změně velikosti okna bez `autoFit`, zachování pohledu při `Undo`/`Redo` bez násilného `Fit()`, dvouvrstvý výběrový obrys, hover, indikace cíle přetažení větve (`UX-E03`), tlačítko `(−)`/`(+)` pro sbalení/rozbalení a ostylovaný inline editor.
- Implementován dočasný soustředěný režim (`F11` / `Ctrl+Shift+F` / tlačítko v liště) s plovoucí kapslí pro návrat (`Esc` / `F11`) a přesným obnovením předchozího rozložení bez ztráty výběru ani rozpracované inline editace.
- Ověřeno: `dotnet build src/Modules/Mastermind -c Release --no-restore` prošlo s 0 chybami a 0 varováními.

### MM-UX-04 · Vizuální galerie struktur a motivů (hotovo)

- `Galleries.cs` implementuje `StructureGallery` (2×2 vektorové schématické náhledy všech 4 podporovaných struktur: *Myšlenková mapa*, *Logický strom*, *Organizační diagram*, *Volné rozložení* – bez přidání nových struktur) a `ThemeGallery` (karty továrních motivů *Modrý*, *Lesní*, *Noční* i vlastních motivů z `library.Themes` vykreslené ze skutečných barev a tvarů `MapTheme`).
- Obě galerie jsou dostupné z horní nástrojové lišty (`PopupHost`) i přímo v kontextu *Plátno a list* pravého inspektoru.
- Vlastní motivy lze v galerii odstranit s potvrzením (`UX-E02`); odstranění odebere pouze záznam z `Library.Themes` a nijak nezmění data ani vzhled otevřených či uložených souborů `.mmind` (které nesou vlastní `Background`, styly uzlů a `Theme`).
- Ověřeno: `dotnet build src/Modules/Mastermind -c Release --no-restore` prošlo s 0 chybami a 0 varováními.

### MM-UX-03 · Kontextový inspektor, boční panely a `workspace.json` (hotovo)

- `WorkspaceLayout.cs` + `WorkspaceLayoutStore` ukládají lokální rozložení (`LibraryOpen`, `InspectorOpen`, `LibraryWidth`, `InspectorWidth`, `ShowGrid`) do `Modules/Mastermind/workspace.json` (schéma 1) přes `RadimHub.Storage.DocumentFile`, `LocalStoragePath.Require` a `enterWriter` mimo `managed/maps` (bez zásahu do Backup V2; poškozený či změněný soubor se nepřepíše).
- Oba boční panely využívají vnořený `RatioSplitContainer` s pamatováním šířky, vzájemně exkluzivním dočasným režimem pod `1040` log. px (bez přepsání preferencí) a samostatným svislým posouváním `PanelScroll.Attach`/`ApplyTheme` (RH-080).
- Levý panel Knihovny nahrazen kompaktní hlavičkou se značkou Mastermind, inline filtrem, výběrem skupiny a bezrámečkovým vlastně vykresleným seznamem map.
- Kontextový inspektor rozdělen do 4 skutečných kontextů (*Plátno a list*, *Téma*, *Výběr · N uzlů*, *Vztah*) s přímou editací poznámky, odkazu (vč. tlačítka otevření), ikony, priority, zaškrtávátka a obrázku bez modálního dialogu, tematickými sekcemi, barevnými vzorníky s kontrastním okrajem a orámovanými `ThemedNumberBox`.
- Přidán hit-test vztahových křivek (`Geometry.HitRelation`), zvýraznění vybraného vztahu, přímá volba klikem, obrácení směru (`Map.ReverseRelation`) a odstranění přes `Del` / inspektor (`UX-E04`).
- `CommitInspectorContent()` se volá před změnou kontextu, přepnutím panelů, soustředěným režimem, uložením, zotavením i zavřením; přepnutí panelů nezruší rozpracovaný inline editor.
- Ověřeno: `dotnet restore -p:RestoreLockedMode=true` a `dotnet build src/Modules/Mastermind -c Release --no-restore` prošly s 0 chybami a 0 varováními.

### MM-UX-02 · Hlavní nástrojová lišta (hotovo)

- Systémový `ToolStrip` a `ToolStripComboBox` nahrazeny kompaktní 44px Fluent lištou (`Workspace.Toolbar.cs`, `UiChrome.cs`) ve 4 zónách (*Panel/Dokument*, *Historie*, *Tvorba/Struktura/Motiv*, *Hledat/Mřížka/Soustředění/Inspektor*).
- Všechny ikony jsou vektorové (GDI+), s tooltipy včetně klávesových zkratek (`Ctrl+B/I/G/F/N/O/S/Z/Y/0/1/+/-`, `F11`), s adaptivním zkrácením popisků na ikony pod `1080` a `920` log. px (bez přetečení při `840 × 600`).
- Přepínače panelů a zobrazení (`preserveEditing: true`) neukončují rozpracovaný inline editor textu.
- Nativní `TextBox`/`ComboBox` v dialozích (`AskName`, `FindTopic`, `ShowLibrary`, `EditContent`) sjednoceny na `FluentTextBox`/`FluentComboBox` a nabídky používají vlastní `FluentMenuRenderer`.
- Ověřeno: `dotnet build src/RadimHub.Shell -c Release --no-restore` prošlo s 0 chybami a 0 varováními.

### Předchozí stav (MM-UX-01)

- **Hotovo:** větev `feature/mastermind-modernization` založena z `main` (`3bf33a0`), dokončen audit všech 10 oblastí, připraven návrh `RH-081` včetně 5 wireframů, přechodového diagramu a plánu bloků MM-UX-02 až MM-UX-07; zapsáno do `docs/MASTERMIND_MODERNIZATION.md` a zaevidováno v `docs/ROADMAP.md`.
- **Nezměněno:** žádný produkční kód ani testy nebyly v MM-UX-01 upraveny; `tests/RadimHub.ImageBatch.Tests/packages.lock.json` zůstává mimo commity.
- **Další krok (brána schválení):** čeká se na schválení návrhu `RH-081` uživatelem (včetně potvrzení navržených užitečných rozšíření UX-E01 až UX-E04). Po schválení bude realizace pokračovat plynule bloky MM-UX-02 až MM-UX-07 na větvi `feature/mastermind-modernization`.
