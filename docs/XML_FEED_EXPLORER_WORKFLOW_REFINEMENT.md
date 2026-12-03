# XML Feed Explorer – zjednodušení pracovních postupů

Pracovní větev: `feature/xml-feed-explorer-workflow-refinement` (z `main` 57ab4e3).

## Cíl

Modul je funkčně bohatý, ale některé úkony a rozvržení nejsou uživatelsky přívětivé: obrazovky jsou
přeplněné tlačítky, postupy mají zbytečné kroky a na povrchu je mnoho technických údajů. Etapa má
modul zjednodušit a zrychlit běžnou práci, bez nové synchronizační služby a bez integrace SharePointu.

## Schválené zadání

Uživatel schválil všechny body níže (2. 12. 2026). Podnětem byl seznam XML-01 až XML-09 z praktického
testování; ten sloužil jako vstup, závazné je toto zadání.

1. **Rozbalovací seznamy (XML-06).** Ve sdíleném `FluentComboBox` zůstává po najetí myší fajfka u
   položky, nad kterou kurzor přejel. Fajfka musí být jen u skutečně vybrané položky.
2. **Mapování.**
   - Jednou akcí „Uložit a indexovat“, editor zůstane otevřený s průběhem (XML-07).
   - „Chybí cesta“ nesmí blokovat ověření u polí, která ve vybraném snapshotu jen nejsou přítomná;
     označení musí být srozumitelné (XML-05).
   - Záznamová cesta a výběr snapshotu: méně opakování, výchozí je nejnovější snapshot s automatickou
     analýzou, starší snapshot jako pokročilá volba (XML-03).
   - Hromadné přijetí jistých návrhů vazeb.
3. **Produktová karta s historií.** Detail produktu má záložku Historie, která se načte sama za výchozí
   období a ze všech feedů, kde se EAN vyskytuje. Hledání podle EAN bez zbytečných dialogů (XML-01).
4. **Jednotné ovládání analýz a detailů (XML-02).**
   - Méně tlačítek pod tabulkami: dvojklik otevře detail, kontextová nabídka nese další akce,
     Ctrl+C kopíruje, místo stránkování Zpět/Další dočítání při posunu.
   - Zrušení jen ve stavovém řádku a v Úlohách, na kartě pouze během běhu.
   - Technické údaje (GUID, hash, relace) pod „Podrobnosti“, lidský stavový řádek, relace analýzy se
     uvolňuje sama.
5. **Feed jako pracovní kontext a Přehled jako fronta práce.**
   - Feed vybraný v Knihovně se přenáší jako předvyplněný rozsah do ostatních sekcí.
   - Přehled ukazuje feedy, které potřebují pozornost, s jedním tlačítkem dalšího kroku.
   - Upřesnění po kontrole 5a (schváleno 3. 12. 2026):
     - Pohlídat životní cyklus pracovního feedu: přejmenování, odstranění, automatické obnovení výběru
       v Knihovně a opětovný výběr stejného feedu po zrušení kontextu.
     - Doplnit ověření předvýběru v Mapování a Prohlížeči.
     - Přehled má být skutečná pracovní fronta, ne další statistika. Ukáže hlavně feedy s neúspěšnou
       aktualizací, bez indexu, vyžadující mapování, se strukturálními změnami ke kontrole, se
       zastaralými daty a se zdroji vyžadujícími schválení.
     - U každého feedu konkrétní důvod a jedno doporučené tlačítko dalšího kroku, které přenese přímo
       na příslušné místo. Při více problémech má přednost ten, který blokuje další práci.
     - Žádná další plánovací služba ani nové duplicitní úložiště stavů; využít stávající infrastrukturu.
     - Známé selhání F2 zůstává evidované pro závěrečnou kontrolu. Cizí výstupy sestavení v `bin`
       a `obj` zůstávají nedotčené.
     - O politice délky hodnot (blok 6) se rozhodne společně po 5b.
6. **Limity délky hodnot (XML-09).** Analýza struktury změří nejdelší hodnotu každé cesty, editor ji
   ukáže a navrhne limit. Politiku při překročení limitu (zastavit indexaci, nebo hodnotu vynechat
   s hlášením) rozhodne uživatel před implementací.
   - Rozhodnutí uživatele (schváleno 3. 12. 2026, blok 5b schválen):
     - Běžná pole: výchozí politika „Vynechat hodnotu a nahlásit“. Klíčová a povinná pole: výchozí
       politika „Zastavit indexaci“. Politika se nastavuje u jednotlivých mapovaných polí.
     - Hodnoty se nikdy automaticky nezkracují.
     - Analýza struktury změří maximální skutečnou délku hodnot jednotlivých cest. Mapovací editor ji
       ukáže a nabídne rozumně zaokrouhlený limit s rezervou. Navržený limit se bez potvrzení
       uživatelem neaktivuje.
     - Jednotná definice délky napříč analýzou, transformacemi a indexací, včetně Unicode
       a vícehodnotových polí.
     - Vynechaná hodnota musí být odlišitelná od prázdné i chybějící. Diagnostika uvede pole, cestu,
       nastavený limit, počet překročení a maximální naměřenou délku.
     - Při zastavení indexace zůstane předchozí aktivní generace nedotčená.
     - Limit a politika jsou součástí revize mapování. Existující mapování bez nastaveného limitu
       funguje beze změny.
     - Budoucí SPB-07D: nové konfigurační hodnoty musí jít zahrnout do záloh mapovacích profilů.
     - Nejdřív se společně ujasní datový model a dopad na worker, katalog a indexaci, potom
       implementace. Známá selhání testů a zbývající ověření 5b zůstávají pro závěrečnou kontrolu.
   - Odsouhlasení návrhu (3. 12. 2026, „GO pro 6a“): datový model z návrhu platí včetně doporučení
     k bodům 1–6. Doplněno:
     - Životní cyklus `StructureValueLengths` je provázaný s retencí snapshotů, nezůstávají osiřelá
       měření.
     - Generace s vynechanými hodnotami je viditelně označená jako dokončená s upozorněním, ne jako
       bezchybná.
     - Politiku Omit u klíčových a povinných polí odmítne samotný engine i validátor importu, nejen
       mapovací editor.
   - Po review 3. 12. 2026 byla schválena oprava 6A.1. Společnou jednotkou měření i stávajících
     limitů zůstává jednotka UTF-16 (`utf16-v1`). Zjednodušit `ValueLength.Of` a `OfChunk`, upravit dokumentaci,
     nápovědu a testy, odlišit naměřenou délku zdroje od délky po transformacích a ověřit zrušení
     měření zavřením dialogu. Katalog zůstává ve verzi 13. Po cíleném ověření commit a push do
     pracovní větve, pak společná kontrola před 6b. Verze komponent a `artifacts/current` se
     v tomto bloku nemění. Sloučení `settings-profiles-backup` je odloženo.
   - Po schválení 6A.1 navazuje 6B. Stop ukončí indexaci při prvním překročení limitu, uvede konkrétní
     pole, selektor, limit a zjištěnou délku a zachová aktivní generaci. U streamované hodnoty jde o dolní
     mez zjištěnou při přerušení. Omit počítá délku bez hromadění nadlimitního textu a eviduje celé
     vynechané hodnoty odděleně od prázdných a chybějících. Platí UTF-16 i technické rozpočty. Ověřit
     přenosné profily a kompatibilitu starších revizí. 6C pokryje zobrazení v analytických sekcích a exporty.
     6B lze ukládat po ověřených blocích. Pracuje se na této větvi bez změn verzí a `artifacts/current`.
   - Po schválení 6B navazuje 6C. Společný stav hodnoty a evidence vynechání se použijí ve vyhledávání,
     detailu produktu, historii, porovnání, kvalitě, duplicitách, párování, obohacování a exportech.
     Vynechání vyjadřuje nesrovnatelnost nebo neúplnost. Platné výskyty zůstávají v původním pořadí,
     u Join se odliší zdroj a výsledek. Stav a diagnostika se exportují odděleně od produktových hodnot.
     Evidence se načítá hromadně a čtečky podporují starší generace. Následují cílené testy a vizuální
     kontrola. Kompletní regrese patří do závěrečné kontroly. Bez změny verzí a `artifacts/current`.

Odloženo: **XML-04** (vazby mimo hlavní záznam, např. kategorie v samostatné větvi spojené podle id).
Jde o novou funkci jádra mapování, workeru i indexace; vrátíme se k ní u konkrétního feedu.
XML-08 je již hotové.

## Pravidla etapy

- Závěrečná kontrola zahrnuje začlenění aktuálního `main` s Kalendářem 0.2.0 do pracovní větve,
  sestavení celého řešení, samostatné review změn, ověření příčin F6.1 a F2 a kompletní dostupnou
  regresi. Vizuální ověření doplní analytické obrazovky s vynecháním ve světlém i tmavém motivu
  a vyšší DPI, pokud je prostředí umožní.
- Blokující nálezy review se opravují po schválení. F6.1 se opraví, pokud jeho příčina souvisí
  s touto větví. Verze komponent se navrhnou podle `MODULE_VERSIONING.md`. Po schválení verzí
  následuje upozornění na zálohu dat modulu a samostatné potvrzení před sestavením do `artifacts/current`.

- Práce po blocích v uvedeném pořadí, po ověření každého bloku commit a push do pracovní větve
  (souhlas uživatele platí jen pro tuto větev).
- Merge do `main` až po review a výslovném souhlasu.
- Verze modulů se zvyšují až při schváleném vydání.
- Testy pracují jen se smyšlenými daty v dočasných složkách.

## Stav předání

### Blok 1 – rozbalovací seznamy (dokončeno)

- Příčina: otevřený nativní seznam posouvá `SelectedIndex` za kurzorem myši. `FluentComboBox` kreslil
  fajfku podle `SelectedIndex`, takže ji dostávala položka pod kurzorem a položky, přes které kurzor
  přejel, si ji ponechaly až do dalšího překreslení.
- Oprava v `src/Shared/Controls/FluentComboBox.cs`: při otevření se zapamatuje potvrzená položka
  a fajfka se během otevření kreslí jen u ní (`CheckedIndex`). Zvýraznění pod kurzorem zůstává.
  Zavřený seznam se chová beze změny.
- Testy (nově naměřené, Release):
  - `RadimHub.Tests --fluent-combo` (nový `FluentComboBoxTests`, zařazen i do `--ui`): 2/2. Test najede
    myší na položku otevřeného seznamu a kontroluje pixely fajfky. Se starou podmínkou kreslení selže.
  - `RadimHub.Tests --fluent-controls`: 3/3, vzhled otevřeného seznamu v obou motivech beze změny.
  - `RadimHub.Tests --module-design`: 9/10. Neúspěšný „Artwork: ImageConverter and fallback retain
    approved pixel baselines“ je známé nesouvisející selhání (viz `docs/KALENDAR.md`); oprava kreslení
    artworku nemění.
  - Sestavení celého `RadimHub.slnx` v Release bez chyb a varování (všichni konzumenti sdíleného prvku).
- Rozsah: změněná je jen cesta kreslení položek otevřeného seznamu, společná pro všechny moduly.
  Proto stačí test sdílené logiky a vizuální kontrola; UI testy jednotlivých modulů se nespouštěly.
- Vizuální kontrola: `docs/evidence/xml-feed-explorer-workflow-refinement/block1-combo-hover.png`.
- Verze: při vydání odpovídá opravě `PATCH` u `RadimHub.Controls` (nyní 0.1.0).

### Blok 2 – mapovací editor (dokončeno)

- **Uložit a indexovat (XML-07).** Postup Ověřit mapování → Potvrdit revizi → potvrzovací dialog →
  nabídka tří tlačítek nahradily dva kroky: **Ověřit mapování → Uložit a indexovat**. Druhý krok potvrdí
  revizi, nastaví ji pro indexaci feedu a zařadí indexaci. Editor zůstane otevřený, ukazuje fázi
  indexace a výsledek („Indexace dokončena · revize r1 je aktivní.“ nebo důvod selhání). Vedlejší akce
  **Uložit bez indexace** revizi potvrdí a nastaví pro příští aktualizaci. U potvrzené revize, kterou
  index ještě nepoužívá, nabízí editor **Indexovat** a lidsky popisuje stav místo technického řádku.
  Samostatné „jen potvrdit bez nastavení indexace“ zaniklo; rozpracovanou práci drží „Uložit koncept“.
  Tím se mění rozhodnutí UX-026/UX-028 z H3 (potvrzení oddělené od indexační politiky).
- **Volitelná pole mimo snapshot (XML-05).** Nové sdílené pravidlo `MappingRules.RequiresObservedPaths`:
  cesty povinných a klíčových vazeb a záznamová cesta musí ve snapshotu existovat, volitelné ne.
  Platí v editoru i v `FeedCatalog.ConfirmEditorDraft`. Volitelná vazba má neutrální stav „Není ve
  snapshotu“ s vysvětlením v nápovědě, povinná/klíčová červený „Chybí ve snapshotu“ a blokuje ověření
  i indexaci.
- **Snapshot a záznamová cesta (XML-03).** Výchozí je nejnovější snapshot (označený „Nejnovější“),
  struktura se analyzuje automaticky. Stránkování je položkami seznamu („Starší snapshoty…“), tlačítko
  „Analyzovat znovu“ se ukáže jen po zrušené nebo neúspěšné analýze. Hash zmizel z popisu snapshotu.
  Záznamová cesta má jeden výběr s počtem záznamů; ruční zadání a jmenné prostory jsou v nabídce
  „Další možnosti“.
- **Hromadné přijetí návrhů.** „Přijmout jisté návrhy (N)“ přijme návrhy se skóre ≥ 85 % bez podobně
  silné alternativy pro stejné pole. Nejisté návrhy zůstanou k ručnímu posouzení.
- `ExplorerOperations.Enqueue` vrací kromě přijetí i dokončení pokusů, aby je editor mohl zobrazit;
  `Queue` se chová beze změny.
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - `RadimHub.XmlFeeds.Tests workflow-mapping` (nový): volitelná vazba mimo snapshot se potvrdí
    i zaindexuje, chybějící záznamová cesta se odmítne, pravidlo pro povinné/klíčové/ExactlyOne.
  - Regrese změněného potvrzení revize: `h3-mapping`, `h3-index`, `f4`, `f41`, `f61`, `f62`, `h2` – vše
    úspěšné. `g31` selhal na kontrole `PRAGMA user_version==11`; katalog má od H3 verzi 12
    (`Catalog.cs`), změna migrace nemění → známé nesouvisející selhání.
  - UI průchody ve skutečném Shellu (izolovaná syntetická data): H3 (Uložit a indexovat s průběhem,
    editor zůstane otevřený), F4 (automatická analýza, hromadné přijetí, chybějící klíč blokuje
    indexaci, Uložit bez indexace), F4.1 (zastaralý důkaz, Uložit bez indexace), F6.1, F6.2, G3.1
    (editor otevřený z monitoru struktury vybere přesný snapshot) – vše úspěšné.
  - F4.1 měl zastaralý krok mimo editor (sémantické schéma od H3 zakládá výchozí skupiny); test nově
    vybírá importovanou skupinu.
  - F6 (Polish): mapovací editor prošel, průchod pak selhal ve vyhledávání při čtení exportu ze schránky
    („Root element is missing“). Vyhledávání změna nezasahuje → nesouvisející, dál nezkoumáno.
- Vizuální kontrola: `block2-index-progress.png`, `block2-index-result.png`,
  `block2-confident-suggestions.png`, `block2-missing-key-dark.png` v
  `docs/evidence/xml-feed-explorer-workflow-refinement/`.
- Verze: při vydání nová funkce → `MINOR` u XML Feed Exploreru, `PATCH` u `RadimHub.XmlFeeds`
  a `RadimHub.XmlProcessing` (uvolněné pravidlo potvrzení).

### Blok 3 – produktová karta s historií a hledání EAN (dokončeno)

- **Záložka Historie v detailu produktu.** Detail výsledku ve Vyhledávání (panel i „Detail v okně“) má
  hned za hodnotami záložku **Historie**. Po otevření se sama načte časová historie produktu:
  - EAN se přečte ze záznamu (stejné pravidlo jako dosavadní předání do Analýzy).
  - Feedy jsou všechny, jejichž aktivní index EAN obsahuje. Feed záznamu je první, nejvýše 4 feedy
    (limit časové historie), při více feedech karta uvede „zobrazeny 4 z N feedů“.
  - Výchozí období je posledních 90 dní.
  - Sledovaná pole jsou prodejní a nákupní cena, sklad a dostupnost, pokud je feedy mapují; jinak název.
  - Ceny vykládá stejným cenovým základem (měna, daňový a množstevní základ), který byl naposledy
    použit v časové historii v Analýze. Bez něj zůstane cena v tabulce se stavem „Nedoložená měna…“
    a graf ukáže jiné číselné pole.
  - Karta ukazuje graf (číselné pole lze přepnout) a tabulku pozorování od nejnovějšího. Relaci
    s připnutými generacemi uvolní hned po načtení.
  - Tlačítko „Historie produktu…“ pod hodnotami nahradilo „Upřesnit v Analýze…“ uvnitř záložky. Předá
    EAN, nalezené feedy i období karty do dialogu časové historie.
- **Přímé hledání EAN v Analýze (XML-01).** Časová historie produktu má na ploše pole „EAN produktu“.
  Enter nebo „Načíst historii“ najde feedy s tímto EAN a načte historii bez dialogu. Použije sledovaná
  pole z posledního nastavení, jinak výchozí pole karty. Dialog „Produkt, období a pole…“ zůstává pro
  vícesložkový klíč, jiné období nebo výběr feedů; po jeho potvrzení se EAN propíše do pole.
  „Exportovat…“ se přesunulo na konec lišty.
- Vyhledávání ve Vyhledávání už pole na ploše a Enter mělo, beze změny.
- Změna je jen v modulu (`ProductHistory.cs` nový, `SearchRecordPane`, `HistoryTimelineSection`,
  `HistoryTimelineDialog`, `ExplorerOperations`). `RadimHub.XmlFeeds` ani jádro se nemění.
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - UI průchod G3 historie (`RADIMHUB_G3_HISTORY_EVIDENCE`), rozšířený: přímý EAN v časové historii
    bez dialogu; karta v okně i v hlavním panelu se načte sama, obsahuje ceny, sklad i mezeru bez
    indexu, nejnovější pozorování nahoře; ceny používají cenový základ z Analýzy; předání do Analýzy
    zachová EAN, feedy a období; po ukončení modulu nezůstane žádný pin. Úspěšné.
  - Regrese dotčených cest: F5 (vyhledávání a detail), F5.1 (zpevnění vyhledávání), G4.5 (časová
    historie a export), F6 včetně fáze po restartu (uložené rozložení) – vše úspěšné.
  - F6 tentokrát prošel celý; selhání „Root element is missing“ z bloku 2 se neopakovalo. Šlo nejspíš
    o obsazenou schránku Windows, stejně jako jednorázové selhání kopírování v G3 během tohoto bloku.
    Jeden běh G3 selhal hned po startu (navigační tlačítko ještě nebylo viditelné). Opakování prošlo,
    změna se startu netýká.
- Neověřeno: karta s více než jedním feedem obsahujícím stejný EAN (testovací data mají EAN jen v jednom
  feedu) a varianta „zobrazeny 4 z N“. Logika je společná s přímým hledáním a omezená limitem 4 feedů.
- Omezení: v úzkém panelu Vyhledávání je graf karty malý. Dělič mezi grafem a tabulkou lze posunout
  (rozložení se ukládá), větší pohled dává „Detail v okně“.
- Vizuální kontrola: `block3-product-card-history-dark.png` (okno detailu, tmavý motiv),
  `block3-product-card-history-light.png` (hlavní panel, světlý motiv), `block3-timeline-direct-ean.png`.
- Verze: při vydání nová funkce → `MINOR` u XML Feed Exploreru (součást stejného vydání jako blok 2).

### Blok 4 – jednotné ovládání analýz a detailů (dokončeno)

Blok je rozdělen na tři části s vlastním commitem:

- 4a – sdílené ovládání tabulek, „Zrušit“ jen během běhu, bez „Ukončit relaci“ (dokončeno),
- 4b – dočítání při posunu místo stránkování Zpět/Další (dokončeno),
- 4c – technické údaje pod „Podrobnosti“ a lidské stavové řádky (dokončeno).

#### 4a – sdílené ovládání tabulek (dokončeno)

- **Společný vzor tabulek.** `ExplorerGrid.AddCommands` a `GridMenu` (`ExplorerUi.cs`) dávají každé
  tabulce stejné ovládání:
  - první příkaz je výchozí, v kontextové nabídce je tučně, spustí ho dvojklik i Enter;
  - další akce řádku jsou v kontextové nabídce, dostupnost se vyhodnotí při jejím otevření;
  - „Kopírovat výběr“ je na konci nabídky s nápovědou Ctrl+C a Ctrl+C dělá totéž;
  - nabídka přebírá písmo tabulky.
- **Tlačítka odebraná pod tabulkami** (akce zůstávají v nabídce řádku pod stejným názvem):
  - Historie sortimentu a hodnot: „Doložené záznamy“ / „Porovnané hodnoty“, „Bez použitelné identity“,
    „Kopírovat výběr“, „Otevřít záznam“, „Důkazy změny…“, „Kopírovat hodnoty“;
  - časová historie: „Důkazy pozorování…“, „Kopírovat výběr“;
  - Duplicity a Kvalita dat: „Členové skupiny“ / „Otevřít záznam“, „Kopírovat výběr“, „Otevřít záznam“
    a „Kopírovat členy“ u členů. Akce už nezávisí na vybrané záložce: skupina otevře členy, nález otevře
    záznam;
  - Porovnání feedů: „Porovnat hodnoty“, „Kopírovat výběr“, „Kopírovat hodnoty“, „Otevřít záznam“;
  - Strukturální změny: pod tabulkou zůstalo „Zkontrolováno“ a pod detailem „Otevřít mapování“.
    Znovu otevření výběru, hromadné označení pozorování nebo stránky, „Otevřít v Knihovně“
    a „Kopírovat diagnostiku“ jsou v nabídce; dvojklik otevře mapování;
  - Obohacování dat: „Kandidáti / upravit…“ (dvojklik a nabídka). Pět tlačítek předvoleb nahradil výběr,
    „Použít předvolbu“ a nabídka „Předvolby ▾“ (Uložit, Duplikovat, Přejmenovat, Odstranit);
  - detail záznamu: „Celá hodnota…“ a „Kopírovat“ (dvojklik, Enter, Ctrl+C a nabídka), detail
    parametru dvojklikem nebo nabídkou;
  - výsledky Vyhledávání: výchozí akcí je „Otevřít detail v okně“, kopírovací příkazy zůstaly v nabídce.
- **„Zrušit“ jen během běhu.** Ve všech analýzách, ve Vyhledávání, v Obohacování i v detailu záznamu
  (čtení a náhled obrázku) je tlačítko zrušení vidět jen během operace a je na konci řady, aby
  neposouvalo ostatní ovládání. Mimo kartu jde úlohu zrušit v Úlohách Shellu.
- **Bez „Ukončit relaci“.** Tlačítko zmizelo z Historie sortimentu, Historie hodnot a časové historie.
  Relace se uvolní při novém spuštění, po vypršení zápůjčky a při zavření modulu, jako dosud.
- Změna je jen v modulu. `MappingPresentation.Action` nově vrací vytvořené tlačítko.
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - Testovací `Click` najde i položku kontextové nabídky se stejným názvem, nový `Available` ověřuje
    dostupnost tlačítka nebo příkazu. G3 nově snímá otevřenou nabídku řádku ve světlém i tmavém motivu.
  - UI průchody ve skutečném Shellu (izolovaná syntetická data): G3 historie, G4.5 obohacování
    a export, G1 porovnání, G2 kvalita a duplicity, G3.1 struktura, G6.2 obrázky, F5 vyhledávání,
    F5.1 zpevnění vyhledávání, F6.2 jednotky, G4.15.1 zpevnění exportu, F6 včetně fáze po restartu –
    vše úspěšné.
  - Občasná selhání mimo změněný kód, opakování prošlo: F5.1 a G3 na čtení schránky (schránku
    mezitím obsadil jiný proces), G4.15.1 hned po startu na navigačním tlačítku. Smyčka opakování
    kopírování v G3 nově zachytí i poškozený obsah schránky.
- Vizuální kontrola: `block4a-row-menu-light.png` (nabídka řádku Historie sortimentu),
  `block4a-row-menu-dark.png` (časová historie, tmavý motiv), `block4a-enrichment-presets.png`.
  Zkontrolovány i snímky Duplicit, Porovnání, Strukturálních změn a detailu záznamu z průchodů.
- Neověřeno: dvojklik, Enter na řádku a klávesa nabídky (Shift+F10) ve skutečné interakci. Průchody
  spouštějí příkazy nabídky přímo a nabídku otevírají programově.
- Verze: při vydání vylepšení ovládání → součást `MINOR` vydání XML Feed Exploreru.

#### 4b – dočítání při posunu (dokončeno)

- **Sdílený mechanismus.** `GridPaging.LoadOnScroll` (`ExplorerUi.cs`) sleduje posun, změnu velikosti,
  zobrazení a aktuální buňku tabulky. Když jsou vidět poslední tři načtené řádky, sekce připojí další
  stránku (`ExplorerGrid.AppendRows`). Po dokončeném čtení `GridPaging.Check` ověří, zda je třeba číst
  dál, takže tabulka se doplní i bez dalšího posunu. Po chybě nebo zrušení se čtení samo neopakuje,
  pokračuje až dalším posunem.
- **Kde nahradilo stránkování** (tlačítka zmizela, stavový řádek ukazuje např. „Načtené identity: N · další se načtou
  při posunu“):
  - Historie sortimentu a hodnot: identity i doložené záznamy (dříve „‹ Zpět“, „Další ›“, „Další záznamy“);
  - Strukturální změny: události (dříve „‹ Předchozí“, „Další ›“). „Zkontrolovat všechny načtené…“
    nahradilo označení stránky;
  - Duplicity a Kvalita dat: skupiny, nálezy i členové (dříve „První“, „‹ Zpět“, „Další ›“,
    „První členové“, „Další členové“);
  - Porovnání feedů: identity i záznamy (dříve „‹ Předchozí“, „Další ›“, „Další záznamy“, „První záznamy“);
  - Obohacování dat: výsledky (dříve „‹ Zpět“, „Další ›“). Rozsah exportu a obrázků „Aktuální stránka“
    se jmenuje „Načtené řádky“, dočítání drží filtr, který byl použit, ne aktuální volbu v seznamu;
  - Vyhledávání: shody (dříve „‹ Předchozí“, „Další ›“). „Kopírovat stránku“ je „Kopírovat načtené
    řádky“, rozsah obrázků „Aktuální stránka“ je „Načtené shody“;
  - detail záznamu: hodnoty (dříve „Další hodnoty“). Načtené stránky hodnot se skládají do jedné tabulky,
    takže pole rozdělené mezi dvě stránky se po dočtení zobrazí celé; pozice v tabulce zůstává.
- Řazení podle sloupce platí pro načtené řádky (jako dříve pro stránku).
- Mimo rozsah zůstalo procházení, které není stránkováním výsledků analýzy: pokusy o stažení v detailu
  feedu („‹ Novější“, „Starší ›“), záznamy v Prohlížeči a náhledu mapování, vzorky ve stromu XML,
  „Další kandidáti“ v okně obohacování a „Další cesty“ ve výběru cesty.
- Změna je jen v modulu (a v testovacím háku).
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - F5 nově ověřuje, že tlačítka stránkování nejsou, posun na konec připojí druhou připnutou stránku
    (40 → 47 shod) a čtení se na konci zastaví. G4.15.1 čeká na nový stavový text Historie hodnot.
  - UI průchody ve skutečném Shellu (izolovaná syntetická data): F5, F5.1, G3.1, G3 historie, G2, G1,
    G4.5, G4.15.1, G6.2, F6.2 a F6 včetně fáze po restartu – vše úspěšné. Po úpravě stavových textů
    znovu F5, G2, G1, G4.5 a G4.15.1 – úspěšné.
  - F5.1 jednou selhal na textové části schránky („text path keeps geometry“), opakování prošlo.
    Kopírování výběru se v 4b neměnilo; jde o známé občasné selhání čtení schránky.
- Neověřeno: dočítání při skutečném posunu kolečkem a posuvníkem. Průchod posouvá aktuální buňkou,
  stejný kontrolní kód však obsluhuje i událost posunu. Syntetická data mají v ostatních analýzách
  méně řádků, než je jedna stránka, takže připojení další stránky je v průchodu ověřené jen ve Vyhledávání.
- Vizuální kontrola: `block4b-search-scroll.png` (Vyhledávání po dočtení 47 shod, bez stránkování),
  `block4b-comparison.png` (Porovnání feedů bez řádku stránkování a tlačítek záznamů),
  `block4b-enrichment.png` (výsledky Obohacování). Zkontrolovány i Duplicity a Kvalita dat. Stavové texty
  mají tvar „Načtené položky: N“, aby nevznikaly chybné tvary typu „1 položek“.
- Verze: při vydání vylepšení ovládání → součást `MINOR` vydání XML Feed Exploreru.

#### 4c – technické údaje pod „Podrobnosti“ (dokončeno)

- **Technické sloupce jsou skryté.** `ExplorerColumn` má příznak `Technical`. Takový sloupec je ve
  výchozím stavu skrytý a zapne se v nabídce záhlaví sloupců (pravé tlačítko na záhlaví), kde ho
  „Výchozí sloupce“ zase skryje. Jde o zkrácené identifikátory generací:
  - Historie sortimentu a hodnot: „Zdroj názvu“ u identit a „Generace“ u doložených záznamů. V Pokrytí
    je prvním sloupcem čitelný čas „Akvizice“, identifikátor generace je skrytý sloupec na konci;
  - Porovnání feedů: „Generace“ v Přítomnosti a v Záznamech (obě tabulky nově mají pojmenované sloupce,
    takže jdou zapnout);
  - Duplicity a Kvalita dat: „Generace“ u členů skupiny;
  - časová historie produktu: „Generace“ u hodnot i akvizic.
  Technické sloupce mají nové klíče (`generation-id`, `name-origin-id`), takže dřív uložené rozložení
  je znovu nezobrazí.
- **Detaily.**
  - Detail záznamu, záložka Zdroj: nahoře feed, skupiny, kdy byla data získána, zda jde o aktuální, nebo
    starší stažení, revize mapování, výskyt, cesta a nalezené pole. Pod nadpisem „Podrobnosti“ režim
    indexu, pořadí v indexu, identifikátory akvizice, generace a revize, SHA-256 a ID pole.
  - Důkazy změny v Historii hodnot a v časové historii: nahoře časy a hodnoty, identifikátory
    a režim indexu pod „Podrobnosti“.
  - Řádek rozsahu Historie sortimentu a hodnot: dvojice generací podle času získání
    („11.11.2026 9:00 → 20.11.2026 9:00“) místo zkrácených identifikátorů.
  - Detail události ve Strukturálních změnách: pozorování s časem získání a pozorování, identifikátory
    struktur a akvizic pod „Podrobnosti“.
  - Nález v Kvalitě dat ukazuje jen číslo záznamu bez identifikátoru generace. Poznámka pokrytí
    v Duplicitách a Kvalitě říká „Získáno …“ místo zkráceného identifikátoru.
  - Okno kandidátů v Obohacování: stav hodnoty srozumitelně (stejný text jako v Porovnání), bez sloupců
    „Podmíněná“ (True/False) a „Generace“. Původ kandidáta ukáže „Otevřít záznam“.
  - Režim indexu má všude český název (Jen struktura, Vybrané cesty, Podle mapování, Úplný), včetně
    detailu feedu a výběru generací v Historii.
- **Stavové a průběhové řádky.** Bez „připínání generací“, „relací“ a „ochrany výsledků“:
  - „Připravuji rozsah…“, „Připravuji vybraná data…“, „Prohledávám indexy feedů…“;
  - Vyhledávání: „prohledané feedy: 2 z 3 · neúplné pokrytí, bez indexu: 1“, vypršení „Platnost
    výsledků vypršela…“;
  - Obohacování: bez „konkrétní generace zůstávají připnuté“, limit výsledku česky; rozsah exportu
    a obrázků „Celý výsledek dohledání“ místo „Celá analytická relace“;
  - Porovnání: „filtr platí pro celý výsledek, seřazeno podle identity“.
- Relace analýz se uvolňují samy (od 4a). Mimo rozsah zůstaly technické přehledy, kde je identifikátor
  hlavním obsahem: auditní okno pokusu, historie akvizic a generací v detailu feedu, výběr generací
  v nastavení Historie a mapovací editor (hash snapshotu). Detail feedu se bude upravovat v bloku 5.
- Změna je jen v modulu (a v testovacím háku).
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - G3 nově ověřuje, že identifikátor generace u doložených záznamů je skrytý technický sloupec a že
    v záložce Zdroj jsou identifikátory pod „Podrobnosti“ až za čitelným původem.
  - UI průchody ve skutečném Shellu (izolovaná syntetická data): G3 historie, G1, G2, G4.5, G4.15.1, F5,
    F5.1, G6.2, F6.2 a F6 včetně fáze po restartu – vše úspěšné napoprvé. Po úpravě řádku rozsahu
    Historie a detailu Strukturálních změn znovu G3 a G3.1 – úspěšné.
- Neověřeno: zapnutí skrytého sloupce v nabídce záhlaví skutečným klikem (mechanismus je beze změny
  z dřívějších etap, nový je jen výchozí stav). Detail feedu se neměnil kromě českého názvu režimu.
- Vizuální kontrola: `block4c-record-details.png` (záložka Zdroj s „Podrobnosti“),
  `block4c-history-scope.png` (rozsah podle času získání, doložené záznamy bez sloupce Generace),
  `block4c-structure.png` (detail události s časy). Zkontrolovány i Porovnání, Duplicity, Obohacování
  a Vyhledávání z průchodů.
- Verze: při vydání vylepšení ovládání → součást `MINOR` vydání XML Feed Exploreru.

### Blok 5 – feed jako pracovní kontext a Přehled jako fronta práce (dokončeno)

#### 5a – pracovní feed z Knihovny (dokončeno)

- **Pracovní feed.** Výběr feedu v Knihovně (jen když ho uživatel vybere v sekci Knihovna) nastaví
  pracovní feed. V Prohlížeči, Mapování, Vyhledávání a Analýzách ukazuje lišta nad obsahem
  „Pracovní feed: … · předvyplňuje rozsah sekcí, ten lze dál měnit“ a tlačítko „Všechny feedy“, které
  pracovní feed zruší. V Knihovně, Přehledu, Úlohách a Nastavení lišta není.
- **Co se předvyplní.**
  - Prohlížeč: výběr snapshotu nabídne snapshot pracovního feedu.
  - Mapování: vybere se řádek feedu (i když se sekce teprve načítá).
  - Vyhledávání: rozsah jen na pracovní feed, řádek rozsahu „Název · s indexem“. „Všechny feedy“
    vrátí rozsah na všechny feedy.
  - Analýzy: Duplicity, Kvalita dat, Historie sortimentu a hodnot, Párování hodnot a Strukturální
    změny. Nastavení Duplicit a Kvality převezme rozsah. Bez spuštěné analýzy ukáže souhrn
    „Rozsah: Název…“, během otevřeného výsledku se jen oznámí, že nový rozsah platí pro další spuštění.
    Historie bez výsledku vyčistí výběr generací jiného feedu a vyzve k výběru generací a klíče.
  - Porovnání feedů, Časová historie a Obohacování se nepředvyplňují, protože pracují napříč feedy.
- Pracovní feed se ukládá do rozložení modulu a po restartu se obnoví jen jako lišta a výchozí
  hodnota. Uložené rozsahy jednotlivých sekcí po restartu nepřepisuje.
- Změna je jen v modulu (a v testovacím háku).
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - F6 nově ověřuje, že lišta v Knihovně není, že se pracovní feed z Knihovny propíše do rozsahu
    Vyhledávání, Duplicit a Historie a že „Všechny feedy“ lištu skryje a vrátí rozsah Vyhledávání na
    všechny feedy. F6 včetně fáze po restartu – úspěšné.
  - Regresní UI průchody, které vybírají feed v Knihovně nebo pracují s rozsahem sekcí (Knihovna, Prohlížeč,
    Mapování, Vyhledávání, Analýzy, rozdělení aktualizace): F2.1, H1, H2.1/H3, F4, F4.1, F5, F5.1, G2, G3 historie,
    G3.1 a UX-005 – vše úspěšné napoprvé.
  - Známé nesouvisející selhání: F2 (registrace a úpravy v Knihovně) čeká na potvrzovací okno „Politika
    feedu“, které z kódu odstranil commit bf9b8f0 v `main` ještě před touto etapou. Změna 5a editor feedu
    nezasahuje. Průchod F2 je potřeba aktualizovat; v této etapě se dosud nespouštěl.
- Vizuální kontrola: `block5a-working-feed.png` (Vyhledávání s lištou pracovního feedu a rozsahem
  předvyplněným na jeden feed), `block5a-working-feed-dark.png` (lišta v Prohlížeči v tmavém motivu).
- Neověřeno UI průchodem: předvýběr snapshotu pracovního feedu v Prohlížeči a výběr řádku v Mapování.
- Verze: při vydání nová funkce → součást `MINOR` vydání XML Feed Exploreru.

#### 5b – Přehled jako fronta práce a životní cyklus pracovního feedu (dokončeno)

- **Fronta práce.** Přehled začíná seznamem „Vyžaduje pozornost (N)“. Každý feed má jeden řádek
  s konkrétním důvodem a jedním tlačítkem dalšího kroku. Pod frontou zůstává „Stav katalogu“ (dlaždice
  a souhrn strukturálních změn) a „Poslední výsledky aktualizací“. Zobrazí se nejvýš 10 feedů. Při větším
  počtu odkaz „Zobrazit všechny v Knihovně (N)“ otevře Knihovnu s filtrem „Vyžaduje pozornost“.
- **Pořadí: rozhoduje, co blokuje další práci.** U feedu s více problémy se ukáže jen první podle tohoto
  pořadí:

  | Pořadí | Důvod | Tlačítko | Kam vede |
  |---|---|---|---|
  | 1 | Zdroj čeká na schválení | Schválit zdroj | detail feedu, záložka Zdroje (vybraný zdroj, „Schválit přístup“) |
  | 2 | Zdroj nelze použít (chybí zdroj nebo přístupové údaje) | Upravit zdroje | detail feedu, záložka Zdroje |
  | 3 | Index podle mapování čeká na potvrzené mapování / indexace nemá vybrané cesty | Otevřít mapování / Nastavit indexaci | sekce Mapování s předvybraným feedem / detail, záložka Indexace |
  | 4–5 | Poslední aktualizace selhala / zdroj byl nedostupný | Zobrazit chybu | detail feedu, záložka Aktualizace s diagnostikou |
  | 6 | Výsledek aktualizace čeká na kontrolu před aktivací | Zkontrolovat | detail feedu, záložka Aktualizace s rozhodnutím o kandidátovi |
  | 7 | Bez indexu (data nestažena / snapshot čeká / snapshot chybí) | Stáhnout a indexovat / Indexovat | zařadí „Aktualizovat při změně“ / „Přeindexovat snapshot“ |
  | 8 | Kritické změny struktury ke kontrole | Zkontrolovat strukturu | Analýza → Strukturální změny jen pro tento feed |
  | 9 | Nový snapshot čeká na indexaci (vyhledávání používá předchozí index) | Indexovat | zařadí „Přeindexovat snapshot“ |
  | 10 | Změny struktury ke kontrole | Zkontrolovat strukturu | Analýza → Strukturální změny jen pro tento feed |
  | 11 | Zastaralá data (index neodpovídá poslednímu snapshotu nebo nastavení) | Aktualizovat | zařadí „Aktualizovat při změně“ |

  Kontrola kandidáta má přednost před kritickou změnou struktury, protože blokuje aktivaci dat.
- **Stávající infrastruktura.** Fronta se počítá při běžném obnovení Přehledu ze stejného čtení katalogu
  jako Knihovna (`ReadLibrary` se strukturálními upozorněními a fronta aktualizací). Úlohy se zařazují do
  stávající fronty aktualizací. Nevzniká žádné nové úložiště stavů ani plánovač. Pravidlo je jedno
  (`FeedAttention`) a používá ho i filtr „Vyžaduje pozornost“ v Knihovně, takže oba seznamy obsahují
  stejné feedy. Filtr Knihovny nově zahrnuje i feed, který zatím nebyl stažen.
- **Kroky a pracovní feed.** Krok, který vede na konkrétní místo (detail, Mapování, Strukturální změny),
  nastaví feed jako pracovní. Krok, který jen zařadí úlohu, pracovní feed nemění, aby šlo v Přehledu
  postupně spustit více aktualizací. Výsledek zařazení se ukáže pod frontou. Dokud úloha feedu čeká nebo
  běží, tlačítko ukazuje „Ve frontě…“ / „Probíhá…“ a je neaktivní.
- **Životní cyklus pracovního feedu.**
  - Pracovní feed nastaví jen volba uživatele v tabulce Knihovny: změna výběru nebo klik na už vybraný
    řádek. Obnovení výběru programem (po restartu, obnovení dat, filtru, otevření z Přehledu) ho nenastaví.
  - Po „Všechny feedy“ lze stejný feed znovu zvolit kliknutím na jeho řádek.
  - Přejmenování: lišta, uložené rozložení a souhrny Duplicit, Kvality a Historie bez výsledku ukážou
    nový název. Rozsah sekcí se nemění.
  - Odstranění: pracovní kontext zmizí a rozsahy se vrátí na všechny feedy (stejně jako „Všechny feedy“).
  - Kontrola proběhne při každém načtení Přehledu, Knihovny a Úloh a jednou po otevření katalogu. Platí
    to i tehdy, když se začíná v sekci bez Knihovny.
- Změna je jen v modulu (a v testovacím háku). Jádro katalogu ani worker se nemění.
- Testy (nově naměřené, Release, sestavení celého `RadimHub.slnx` bez varování):
  - Nový UI průchod **UX-5B** (`RADIMHUB_UX5B`, smyšlené feedy v izolované složce). Ověřuje:
    - pořadí fronty, důvody a tlačítka pro zdroj ke schválení, neschválené mapování, selhanou
      aktualizaci, feed bez indexu a zastaralá data;
    - přednost blokujícího problému u feedu s více problémy;
    - přechody: detail na záložce Zdroje a Aktualizace, Mapování s předvybraným feedem a Strukturální
      změny pro jeden feed po skutečné aktualizaci se změnou struktury;
    - zařazení aktualizace do stávající fronty bez změny pracovního feedu;
    - odkaz na Knihovnu se stejným počtem feedů (12);
    - předvýběr snapshotu v Prohlížeči;
    - životní cyklus pracovního feedu: přejmenování, obnovení výběru bez nastavení kontextu, opětovná
      volba kliknutím a odstranění registrace přes detail feedu.

    Výsledek: úspěšné.
  - G3.1 nově ověřuje, že kontrola kandidáta má ve frontě přednost před kritickou změnou struktury
    a že vede na rozhodnutí o kandidátovi. Úspěšné. První verze nové kontroly v testu chybně
    očekávala opačné pořadí; opravil se test, ne kód.
  - Regresní UI průchody nad Knihovnou, Přehledem a pracovním feedem: F6 včetně fáze po restartu, H1,
    F2.1 a UX-005 – úspěšné. Duplicity, Kvalita, Historie a Mapování se změnily jen v cestě
    přejmenování. Ostatní cesty zůstaly beze změny, proto se G2, G3 historie, F4 a H2.1/H3 znovu
    nespouštěly (výsledky z 5a).
  - Známé nesouvisející selhání F2 zůstává evidované pro závěrečnou kontrolu (viz 5a).
- Vizuální kontrola:
  - `block5b-work-queue.png` a `block5b-work-queue-dark.png` – fronta v obou motivech, řádek je
    souvislý pruh včetně tlačítka;
  - `block5b-mapping-step.png` – Mapování s předvybraným feedem a lištou;
  - `block5b-structure-step.png` – Strukturální změny pro jeden feed;
  - `block5b-review-first.png` – G3.1, kontrola kandidáta před strukturou.
- Neověřeno UI průchodem: krok „Upravit zdroje“ (zdroj bez přístupových údajů) a „Nastavit indexaci“
  (výběrový index bez cest) a přechodné texty tlačítka „Ve frontě…“ / „Probíhá…“. Jde o stejné přechody
  jako ověřené kroky; samotný text pravidla je v `FeedAttention`.
- Verze: při vydání nová funkce → součást `MINOR` vydání XML Feed Exploreru.

### Blok 6 – limity délky hodnot (návrh odsouhlasen, rozpracováno)

#### Stav před blokem 6 (zjištěno v kódu)

- Limit už existuje: `MappingField.ValueLimit` (výchozí 16 384, nastavitelný 1–65 536 v editoru vazby)
  a `CountLimit` pro počet hodnot. Hodnota `ValueLimit` se ukládá v každé revizi mapování.
- Každé překročení dnes zastaví celou úlohu chybou `MappedValueLimit`. Kontroluje se ve workeru při
  čtení původní hodnoty (`MappingSink`), po každé transformaci, po interpretaci, po spojení (Join)
  i po převodu jednotek. Hostitel totéž znovu ověří (`MappingWorker`, `IndexWorker`).
- Délka se všude měří jako `string.Length`, tedy v jednotkách UTF-16: emoji se počítá za 2 znaky.
- Analýza struktury (`PathStatistics`) délku hodnot neměří. `Minimum` a `Maximum` jsou počty výskytů
  v rodiči. Struktura se archivuje v `StructureHistory` a porovnává se celá
  (`HistoryConflict`, otisk `Shape`).
- Sémantický index přijme jen pole bez hlášených problémů (`IndexWorker`: `Issues.Length==0`). Jiný
  problém ukončí sestavení (`IndexMappingException`). Index nemá žádný stav buňky „vynecháno“.
- Při selhání sestavení zůstává aktivní předchozí generace (`ResultGeneration=a.Previous`).
- Zálohy mapování (`MappingBackup`) obsahují celé revize včetně plánu, takže nová pole revize do nich
  přejdou automaticky.

#### Navržený datový model

- **Revize mapování (`MappingField`):**
  - `ValueLimit` zůstává limitem délky jedné uložené hodnoty.
  - Nové volitelné pole `Overflow` (`Stop` / `Omit`) se zapisuje jen při nastavení. Hodnota `null`
    znamená dosavadní chování (zastavit).
  - JSON stávajících revizí, jejich otisky, důkazy náhledu i zálohy se proto nemění. Nová hodnota
    se v zálohách (SPB-07D) objeví sama, protože je součástí plánu revize.
- **Jednotná délka (`ValueLength`):**
  - Jedna funkce v `RadimHub.XmlProcessing`, kterou používá analýza, transformace, interpretace,
    převod jednotek, kontrola hostitele i editor.
  - Jednotka: počet jednotek UTF-16 (`string.Length`). Například 😀 má 2 jednotky, složené „é“
    má 1 a rozložené 2. Text se při měření nenormalizuje.
  - Měří se text po XML parsování (entity rozvinuté, CDATA zahrnuté) bez ořezu mezer. Ořez je
    transformace.
  - Při čtení po částech se délky částí sčítají. Počet jednotek se zachová i při rozdělení
    dvojice náhradních znaků mezi části.
- **Co se měří a vynechává:**
  - Každá uložená hodnota zvlášť: každý výskyt původní hodnoty (i výskyty, které politika First/Last
    nevybere, protože se ukládají mezi původními) a každá interpretovaná hodnota po transformacích.
  - U spojení (Join) se měří výsledný text včetně oddělovačů.
  - Při překročení se vynechá celá hodnota, původní i interpretovaná. Ostatní hodnoty
    vícehodnotového pole zůstanou.
  - Kardinalita (povinnost, minimum, ExactlyOne) se počítá ze zdrojových výskytů. Vynechání proto
    samo nevyvolá „chybí“ ani „kardinalitu“.
- **Analýza struktury:**
  - Nová měření se ukládají mimo `PathStatistics`: pro každou cestu nejdelší přímý text
    (resp. hodnota atributu) a nejdelší textová hodnota elementu včetně potomků (pro TextMode
    StringValue).
  - Ukládají se do nové tabulky vázané na otisk snapshotu (`StructureValueLengths`: hash, verze
    algoritmu, cesta, délky).
  - Archivované struktury, otisky ani sledování strukturálních změn se tím nemění. Změna délky není
    strukturální změna.
  - Starší snapshoty délky nemají. Editor nabídne „Změřit délky“, pokud je snapshot dostupný.
- **Worker:**
  - Při `Omit` vynechá hodnotu, pokračuje a do `FieldValues` přidá volitelný seznam vynechaných
    hodnot (pořadí, fáze původní/interpretovaná, délka). Do počítadel patiček přidá souhrn po polích:
    počet překročení, počet záznamů a maximální délku.
  - Nepřekročitelný zbytek hodnoty jen počítá, neukládá, takže paměť zůstává omezená limitem.
  - Při `Stop` (i `null`) ukončí průchod při prvním překročení s diagnostikou `MappedValueLimit`.
- **Index:**
  - Nová tabulka vynechaných hodnot pro generaci (generace, záznam, pole, pořadí, fáze, délka)
    a souhrn generace po polích (pole, cesta/selektor, limit, politika, počet překročení,
    záznamy, maximum).
  - Migrace schématu indexu, bez dopadu na stávající generace.
  - Vyhledávání vynechané hodnoty neindexuje.
  - Kontrola v `IndexWorker` přijme vynechání jen u polí s politikou `Omit`.
- **Katalog a aktualizace:**
  - Souhrn překročení se uloží k pokusu o aktualizaci (u `Stop`) i ke generaci (u `Omit`).
  - Detail feedu (Aktualizace) a fronta v Přehledu ukážou konkrétní důvod: pole, cesta, limit, počet
    překročení a maximální délka.
- **Editor mapování:**
  - U vazby ukáže nejdelší naměřenou zdrojovou hodnotu cesty před transformacemi, navržený limit
    s tlačítkem „Použít návrh“ a volbu politiky. Návrh vychází ze zdroje. Limit platí také po
    transformacích a pro výsledek spojení hodnot. Návrh se do konceptu zapíše jen tímto tlačítkem
    a aktivuje se až potvrzením revize.
  - Nové vazby dostanou výchozí politiku: klíčová a povinná pole Zastavit, ostatní Vynechat.
- **Zobrazení:**
  - Vynechaná hodnota je všude označená „⟨vynecháno · 1 204 znaků, limit 1 000⟩“, odlišně od
    „⟨prázdné⟩“ i „—“ (chybí). Platí to pro detail záznamu, Historii hodnot, Kvalitu, Porovnání,
    Obohacování a export.
  - V porovnáních je vynechaná hodnota nesrovnatelná.

#### Body k rozhodnutí

1. Jednotka délky: po review 6a schváleno zachování jednotek UTF-16 pro měření i stávající limity.
2. Klíčová a povinná pole: politika pevně Zastavit (doporučeno; vynechání by stejně vedlo k chybě
   klíče nebo povinného pole), nebo jen výchozí s možností změny.
3. Stávající revize: `null` zůstává Zastavit i po úpravě v editoru. Doporučené politiky se nastaví jen
   u nových vazeb a u stávajících až výslovnou akcí „Nastavit doporučené politiky“ (doporučeno).
4. Zastavení: v zadání 6B schváleno ukončení při prvním překročení a diagnostika tohoto výskytu.
5. Návrh limitu: maximum + 25 % rezervy, zaokrouhleno nahoru na 2 platné číslice (412 → 520,
   87 → 110, 13 200 → 17 000), nejméně 16, nejvýš 65 536.
6. Strukturální a výběrový index (bez mapování) mají vlastní technický limit `IndexValueLimit`. Ten
   zůstává beze změny mimo rozsah bloku.

#### Navržené dělení

- 6a – `ValueLength`, měření délek v analýze struktury a jejich uložení, zobrazení a návrh limitu
  v editoru. Bez změny chování indexace.
- 6b – `Overflow` v revizi, worker (Omit se souhrnem a Stop s okamžitým ukončením), index (vynechané hodnoty
  a souhrn), kontrola hostitele, diagnostika aktualizace a důvod ve frontě Přehledu. Ověření, že
  stávající revize fungují beze změny a předchozí aktivní generace zůstane.
- 6c – zobrazení vynechaných hodnot ve všech čtenářích a exportu.

#### 6a – původní měření délek a návrh limitu (`ec7ee14`)

Tato část zachycuje první implementaci a její ověření. Aktuální definici délky a stav ověření uvádí 6A.1.

- **`ValueLength`** (`RadimHub.XmlProcessing`): délka ve znacích Unicode (`Of`), příspěvek části
  textu při čtení po částech (`OfChunk`, rozdělená dvojice surrogátů se započte jednou) a návrh limitu
  (`Suggest`: maximum + 25 %, nahoru na 2 platné číslice, 16–65 536). Identifikátor definice
  `codepoints-v1` se ukládá u měření. Běžný text bez surrogátů vyřídí jedno vektorizované hledání.
- **Analýza struktury:** `StructureBuilder` měří pro každou cestu nejdelší přímý text (u atributu
  hodnotu) a nejdelší text včetně potomků. Atributy ani komentáře se do textu prvku nepřičítají,
  CDATA ano. `XmlAnalysis.ValueLengths` má stejné pořadí jako `Structure`. `PathStatistics` se
  nemění, takže archivované struktury, otisky ani sledování strukturálních změn nejsou dotčené.
- **Přenos z workeru:** volitelné `ValueLengths` v patičce `MappingFooter` (jen analýza struktury)
  a `IndexFooter` (každá indexace). Hostitel ověří identifikátor definice, počet a rozsahy. U analýzy
  struktury bez měření a u jiných režimů s měřením odmítne odpověď jako porušení protokolu. Do patiček
  předávaných dál (zprávy o aktualizaci) se měření nekopíruje.
- **Katalog, verze 13:** tabulka `StructureValueLengths(hash, algorithm, path, text, deep)` s cizím
  klíčem na `Snapshots` (kaskáda). Retence: trigger při změně stavu souboru snapshotu na `Missing`
  smaže jeho měření a druhý trigger pro nedostupný snapshot nové měření neuloží. Měření se ukládá při
  analýze pro mapování i při každé indexaci, ve stejné transakci jako dokončení generace. Stejný hash
  znamená stejný obsah, proto se uložené měření nepřepisuje.
- **Starší snapshoty:** `FeedMapping.MeasureValueLengthsAsync` změří délky samostatným průchodem,
  strukturu ani historii nemění.
- **Editor vazby:** řádek „Naměřená délka“ pod limitem hodnoty. Text: „Nejdelší hodnota ve snapshotu:
  960 znaků · návrh limitu 1 200“, případně „· nastavený limit je nižší“ nebo „přesahuje nejvyšší
  možný limit 65 536“. Délka se vybírá podle způsobu extrakce (přímý text / včetně potomků) a měří se
  na původní hodnotě před transformacemi.
  - „Použít návrh“ jen vyplní limit v dialogu vazby. Platí až po „Použít vazbu“, uložení konceptu
    a potvrzení revize; dialog to uživateli napíše.
  - „Změřit délky“ se nabídne u snapshotu bez měření.
- **Připomínka z review:** vynucení limitu počítalo jednotky UTF-16, zatímco měření počítalo znaky
  Unicode. Neshodu řeší 6A.1 zachováním jednotek UTF-16 i pro měření.
- **Úpravy testů:** řetězce, které v testech vracejí katalog na starší verzi, nově odstraní i měření
  (`DropValueLengths`). Tři kontroly verze katalogu byly zastaralé už od zavedení verze 12 (5268a8c)
  a selhávaly: „neznámá verze“ v sadách `check` a `c1` nově používá 14, migrace v G3.1 očekává 13.
  Fixture protokolu RHM2 posílá platné měření a nový režim L ověřuje odmítnutí analýzy bez měření.
- **Spouštění testů XmlFeeds:** sady se spouštěnými fixture procesy (`mapping`, `b1`) potřebují na
  počítači s .NET instalovaným jen pro uživatele samostatné sestavení, protože `WorkerClient` záměrně
  maže proměnné prostředí: `dotnet publish tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64
  --self-contained true -p:RestoreLockedMode=true --artifacts-path artifacts/xml-refine/sc`.
- **Testy (nově naměřené 3. 12. 2026, finální kód):**
  - `RadimHub.XmlProcessing.Tests`: všech 11 PASS včetně nového `ValueLengths` (code points,
    rozdělená dvojice surrogátů, návrh limitu, přímý text / text včetně potomků, atribut, CDATA,
    komentář, vícehodnotové maximum, astrální text po částech, odmítnutí neplatného měření).
  - `RadimHub.XmlFeeds.Tests` `v6a` (nová): přenos z workeru, doměření staršího snapshotu, retence
    (Missing smaže, vložení pro chybějící snapshot se ignoruje), migrace 12 → 13, uložení při indexaci
    – PASS.
  - Regrese sdíleného kódu (analýza struktury, patičky workeru, migrace katalogu): `mapping`
    (včetně režimu L), `check`, `c1`, `b1`, `index`, `h3-mapping`, `f4`, `f61`, `g31`, `h2`,
    `update-recovery`, `updates`, `d1`, `h1-sources`, `g11`, `g21`, `workflow-mapping` – PASS.
    Sady `v6a`, `check`, `mapping` a `index` proběhly znovu po posledních úpravách kódu, ostatní
    na předposledním stavu (rozdíl: ochrana proti null v `Verify` a vektorizované počítání).
  - UI journeys: V6A (nový), F4, H3 – PASS. Dialog vazby se mění pro všechny vazby, proto F4 a H3.
  - **F6.1 – FAIL**, krok „same normalized value from both suppliers“: obě sémantické indexace
    proběhly (Current s generací), hledání ale nevrátilo 3 výsledky. Pravděpodobná příčina je blok 5:
    vyhledávání respektuje pracovní feed a journey vybírá feedy v Knihovně, čímž ho od 5b nastaví.
    Změny 6a výsledky hledání neovlivňují (jen ukládají měření a ověřují patičku). Neověřeno, evidováno
    pro závěrečnou kontrolu; F6.1 se po bloku 5 do 6a nespouštěl.
  - Benchmark analýzy 600 MB (`RadimHub.XmlProcessing.Tests bench`) byl na tomto stroji silně
    rozkolísaný (sparse 43 / 17 / 27 MB/s, replay 2,4 až 101 s), proto ho nelze použít jako doklad.
    Odhad: přidané počítání je jedno vektorizované hledání nízkého surrogátu na blok textu a dvě čísla
    na uzel, tedy řádově desetiny sekundy na 1,2 GB textu proti sekundám parsování. Srovnání se stejným
    strojem bez změny zůstává otevřené.
- **Vizuální kontrola:** dialog vazby ve světlém i tmavém motivu (`block6a-*`): stav bez měření
  s „Změřit délky“, změřené maximum s návrhem, upozornění na nižší limit se zalomením do šířky sloupce.
  Text měření má vlastní řádek a tlačítka jsou pod ním, takže se nic nepřekrývá ani při delším textu.
- **Otevřené po 6a:** zrušení měření zavřením dialogu během běhu workeru bylo předáno do 6A.1.
  Velikost patičky s 8 192 cestami se ověřila výpočtem (odhad ~150 kB, limit zprávy 1 MB).
- Verze: součást `MINOR` vydání XML Feed Exploreru spolu s 6b a 6c.

#### 6A.1 – sjednocení měření se stávajícími limity UTF-16

- `ValueLength.Of` a `OfChunk` vracejí délku UTF-16. `StructureBuilder` používá jediný čítač přímého
  textu pro měření i stávající technický limit. Kontroly mapování, transformací a indexace již
  používají jednotky UTF-16 a zachovávají význam limitů uložených v revizích.
- Worker a hostitel používají identifikátor `utf16-v1`. Katalog v13 vybírá měření podle algoritmu,
  takže snapshot s výsledky `codepoints-v1` lze znovu změřit bez změny schématu nebo historie struktury.
- Dialog ukazuje maximum zdroje před transformacemi a z něj odvozený návrh. Nápověda u limitu vysvětluje
  platnost i po transformacích a pro spojenou hodnotu. Pokud se dialog během měření zavře, zruší se
  úloha a po zrušení se její výsledek nepromítá do editoru.
- V Release prošlo 11/11 testů `RadimHub.XmlProcessing.Tests` včetně měření po částech
  a kontroly identifikátoru v patičce. `RadimHub.XmlFeeds.Tests v6a` prošlo 6/6 kontrol včetně doměření po změně
  algoritmu v katalogu v13, hranic limitu pro zdrojové, transformované a spojené hodnoty, retence
  a uložení měření při indexaci.
- Při UI průchodu V6A (`RADIMHUB_V6A`) zavření dialogu během měření v ukázkovém XML ukončilo worker
  a Shell označil úlohu jako zrušenou. Katalog neměl výsledek zrušeného pokusu. Měření po novém
  otevření dialogu prošlo a návrh se dal použít v konceptu vazby. Ověřen také výpočet délky názvu
  s emoji a zachování konceptu po zavření dialogu bez použití vazby.
- Vizuální kontrola dialogu při 96 DPI v obou motivech zahrnula stav před měřením, návrh a upozornění
  na nižší limit. Snímky `block6a1-*` jsou v `docs/evidence/xml-feed-explorer-workflow-refinement/`.
- Rozsah odpovídá změnám v měření, patičce protokolu, katalogu a dialogu. Z předchozího bloku zůstává
  odhad velikosti patičky s 8 192 cestami bez měření a jsou evidována známá selhání F2 a F6.1.
  Nezměněné regresní sady, benchmarky a jiná DPI se v této opravě nespouštěly.
- Oprava navazuje na rozpracované vydání XML Feed Exploreru. XML Processing, XML Feeds, worker a Shell
  se pro tuto pracovní etapu samostatně nevydávají. Pro lokální ověření se použil izolovaný Release
  build pro Windows x64 v `artifacts/xml-refine/6a1/`.

#### 6B.1 – kontrakt revize a přenosný profil

- Volitelné `Overflow` se serializuje jen při nastavení. `null` v revizi vyjadřuje původní Stop.
  Engine odmítá Omit u povinných polí a u klíčů předaných v požadavku. Katalog kontroluje klíče
  i při ukládání konceptu a importu, včetně konfigurací, jejichž část by byla při importu vyřazena.
- Přenosný profil s explicitní politikou používá formát v4, aby starší čtečka politiku nepřehlédla.
  Profily bez ní používají dosavadní formáty v1–v3. Databázové revize bez politiky mají stejné JSON
  bajty jako dřív, takže se pro jejich otisky a důkazy nic nepřepočítává.
- Ověřeno v Release (`RadimHub.XmlFeeds.Tests v6b-policy`): shoda starého JSON po bajtech, export a
  import staršího profilu a obou explicitních politik, odmítnutí Omit u klíče a povinného pole a
  odmítnutí neznámé politiky. Následuje zpracování překročení ve workeru a ukládání a zobrazení diagnostiky.

#### 6B.2 – zpracování limitu a ověření dat workeru

- Stop vrací strukturovanou diagnostiku prvního překročení. Obsahuje identitu pole, pořadí záznamu,
  pořadí hodnoty, fázi a délku. U přerušeného čtení je délka dolní mez. Omit u proudového selektoru po
  překročení uvolní prefix a jen dopočítá délku. Kontextové selektory dál ověřuje omezená páska událostí
  pod stávajícím `SubtreeBudget`. Při extrakci z ní se nadlimitní hodnota mapování neskládá do řetězce.
- Vynechání ve fázi transformace odstraní i její původní hodnotu. Pokud překročí limit až spojený
  výsledek Join, jeho jednotlivé přípustné zdrojové hodnoty zůstávají. Prázdný řetězec se ukládá jako
  hodnota, chybějící selektor nemá výskyt. First, Last a kardinalita používají zdrojová pořadí a počty.
- Hostitel ověřuje politiku, pořadí, fázi, délku i souhrn přijatých vynechání. Evidence se započítává
  do rozpočtu záznamu, IPC a kvóty indexování. Počet zdrojových výskytů zahrnuje i vynechané hodnoty.
- V Release prošlo `v6b-worker` (včetně zdrojové hodnoty dlouhé 300 000 jednotek, transformací,
  Join, atributu, kontextového XPath, předčasného Stop a `CountLimit`). Prošly cílené regrese `v6a`,
  `h3-mapping`, `h2` a `f61`, které pokrývají změněnou extrakci, jednotky a protokol obou workerů.
- Další část uloží ověřená vynechání a souhrny společně s generací a doplní diagnostiku aktualizací.

#### 6B.3 – evidence v indexu a audit aktualizací

- Katalog v14 ukládá pořadí vynechané hodnoty, fázi a délku u těla záznamu. Přírůstková generace
  může sdílet tělo i s evidencí. Souhrn s názvem pole, selektorem, limitem, počtem překročení,
  počtem záznamů a nejvyšší délkou se ověří proti uloženým datům a uloží samostatně pro generaci.
  Retence odstraní vynechání až spolu s posledním odkazem na tělo záznamu.
- Aktivní generace s vynecháním má příznak upozornění. Pokus o aktualizaci nese souhrn, včetně ověření
  beze změny snapshotu. První překročení při Stop je v auditu pokusu i neúspěšné generace. Kandidát se
  neaktivuje a případné dříve zapsané dávky se uklidí standardním mechanismem neúspěšných generací.
- V Release prošlo `v6b-index` (migrace 13 → 14, export a import zálohy s politikou, Omit, vyhledávání
  zachovaných hodnot, sdílená těla, retence a kvóta indexu, Stop s aktivní předchozí generací),
  `h3-index`, `v6a`, `g31`, `g21`, `check`, `mapping` a `index`. `check` a protokolové testy používají
  samostatné sestavení testovacího hostitele pro procesy spouštěné bez uživatelského prostředí.
- Rozšířený `v6b-worker` navíc ověřil nadlimitní převod jednotek, pořadí uložených hodnot s proveniencí,
  rozpočet záznamu při větším počtu vynechání a zachování rozpočtu kontextového selektoru.

#### 6B.4 – volba politiky a upozornění v modulu

- Nová běžná vazba dostane Omit. Editor u povinných a klíčových polí vynutí Stop. Uložené implicitní
  Stop zůstává při běžné editaci implicitní. Akce „Nastavit doporučené politiky“ mění pouze implicitní
  politiky volitelných vazeb v konceptu. Pro změnu jedné vazby je k dispozici volba přímo v jejím dialogu.
- Editor hlásí vynechání při náhledu i po indexaci. Přehled a Detail feedu zobrazují konkrétní pole, selektor,
  limit a diagnostiku. Generaci a výsledky úloh s vynecháním označuje upozornění. Bezpečná kopie auditu
  používá identifikátory a čísla bez textu selektoru.
- Ověření v izolovaném sestavení Release pro Windows x64 zahrnulo průchod V6B (`RADIMHUB_V6B`), který
  ověřuje novou i existující vazbu, povinná a klíčová pole, výslovné doporučení politik, Omit v Přehledu
  a na Aktualizacích, Stop a zachování aktivní generace. Prošel také V6A kvůli změněnému dialogu vazby,
  včetně zrušení probíhajícího měření. Snímky `block6b-*` ve světlém a tmavém motivu
  při 96 DPI jsou v `docs/evidence/xml-feed-explorer-workflow-refinement/`.
- Rozsah nového ověření pokryl změněné cesty mapování, protokolu, indexace, migrací a UI. Sady související
  s jinými funkcemi, kompletní finální regrese a monitor s jiným DPI zůstávají mimo ověření 6B. Výsledek
  ani snapshoty nepocházejí z provozních dat. Zobrazení jednotlivých vynechání v analytických sekcích
  a exportech patří do 6C.
- 6B je součástí plánovaného vydání modulu s 6C. Pro ověření na jiném počítači je nutné sestavit Shell
  s aktuálním workerem. Verze komponent a `artifacts/current` se zde nemění.

### Blok 6C – evidence vynechání ve čtečkách, analýzách a exportech

- Stav hodnoty rozlišuje chybějící, prázdnou, přítomnou, úplně vynechanou a neúplnou hodnotu.
  Evidence se načítá v dávkách podle připnutého těla záznamu. Platí také pro přírůstkové generace
  se sdílenými těly. Starší generace dál fungují bez doplnění evidence.
- Vyhledávání a detail produktu zobrazují zachované výskyty v pořadí a údaj o vynechání. Bez shody
  v dotčeném rozsahu hromadného hledání zůstává výsledek neověřený. Historie produktu, párování dvou
  generací a porovnání feedů vyřazují neúplné operandy ze srovnání. Vynechaný výsledek Join ponechává
  původní hodnoty dostupné pro porovnání zdroje. Kvalita a duplicity odlišují vynechání hodnoty
  a identifikátoru. Obohacování zobrazuje důkaz vynechání, neúplného kandidáta nelze použít.
- Export promítá zachovaná data a evidenci do samostatných buněk. Diagnostika uvádí fázi, počet a limit
  i nejvyšší naměřenou délku v UTF-16. Přehledové exporty uvádějí souhrn, detailní exporty přesný stav
  a hodnoty dostupné v dané fázi.
- Test `v6c` prošel na syntetických feedech se sdílenými těly záznamů, chybějícími a prázdnými
  hodnotami, neúplným vícehodnotovým polem a vynechaným Join. Pokryl čtení a vyhledávání, porovnání,
  historii, kvalitu, duplicity, obohacování a skutečný CSV export. `v6b-index` prošel pro kompatibilitu
  a čtení evidence z indexace.
- Prošly cílené sady F5, G1, G2, G3.2, G3.3, G4, G5, G5.1 a H2 včetně CSV a XLSX. Pokrývají čtečky
  se staršími daty, sdílené analytické čtení a projekci exportu. Izolované sestavení Shellu a workeru
  v konfiguraci Release pro Windows x64 prošlo.
- Průchod `RADIMHUB_V6C` ověřil vyhledávání, detail a historii produktu ve světlém motivu a porovnání
  a kvalitu dat v tmavém motivu. Snímky `block6c-*` při 96 DPI jsou v
  `docs/evidence/xml-feed-explorer-workflow-refinement/`. Vizuální ověření ostatních analytických
  obrazovek s konkrétním vynecháním a jiné DPI zůstávají na závěrečnou kontrolu.
- Změna patří do připravovaného vydání modulu. Samostatné vydání 6C se neprovádí. Pro ověření na jiném
  počítači je nutné sestavit Shell s aktuálním workerem. Verze komponent a `artifacts/current` se nemění.

### Celkově

- **Etapa je sloučená do `main` (3. 12. 2026, merge `f9c242e` se `--no-ff` nad `9cd670a`).**
  Uživatel vyzkoušel sestavení z `artifacts/current` a potvrdil, že vše funguje. Zbývá ověření při
  vyšším DPI a evidovaná selhání širší regrese (viz Sloučení do `main` na konci dokumentu).
- Schváleny bloky 1–5B.
- Schváleny 6A.1 a 6B. Blok 6C je implementovaný a cíleně ověřený. Opravy dvou blokujících připomínek
  ze závěrečného review jsou popsané níže.
- F6.1 byl opraven v testu a znovu prošel. Dřívější selhání F2 se potvrdilo nezávisle na změnách etapy.
- Katalog má po 6B schéma v14. Přenosné profily s explicitní politikou používají formát v4.
- Podrobnosti o integraci, zbývajících rozhodnutích a regresi jsou v závěrečné kontrole níže.

### Závěrečná kontrola – integrace a ověření dřívějších selhání

- `main` s Kalendářem 0.2.0 (`82724a7`) je ve větvi od slučovacího commitu `7a5b405`.
  Soubory změněné v obou větvích se nepřekrývaly. Sestavení všech 21 projektů řešení v Release prošlo
  bez chyb a varování. Shell s workerem se také publikoval pro Windows x64 do izolovaného kandidáta.
- F6.1 na sloučené větvi znovu selhal v kroku očekávajícím tři shody od dvou dodavatelů. Výběr
  druhého feedu v Knihovně při reindexaci předvyplní rozsah vyhledávání podle schváleného chování
  bloku 5. Test teď nejdřív ověří pracovní feed a pak výslovně přepne na všechny feedy. Celý průchod
  F6.1 po opravě prošel. Chování aplikace odpovídalo zadání a oprava se týká testu.
- F2 znovu selhal na čekání na potvrzovací okno „Politika feedu“. `bf9b8f0` ještě před odbočením
  etapy přesunul validaci registrace do samotného dialogu. Na současném `main` i ve větvi je
  `FeedEditor.cs` shodný. Test stále vyžaduje staré modální okno, takže jde o dřívější selhání testu.
- Změny verzí a sestavení do `artifacts/current` čekají na rozhodnutí uživatele.

#### Review proti `main`

##### Blokující nálezy před vydáním

Nálezy v původním sestavení. Stav schválených oprav je uvedený níže.

1. **Vynechání dílčího parametru se ztrácí ve vyhledávání a v exportu shod.**
   `FeedIndex` indexuje dílčí parametr pod identifikátorem rodičovského pole, ale vynechání ukládá
   pod identifikátorem konkrétní vazby. `OpenSession` porovnává seznam dostupných polí pouze s přesnými
   identifikátory vynechaných vazeb. `ExportSources.Search` obdobně porovnává identifikátor shody
   s identifikátorem dílčí vazby. Syntetická reprodukce se dvěma výskyty téhož parametru potvrdila
   jednu evidenci v detailu, stav `NotFound` v hromadném hledání vynechaného výskytu a nulovou
   evidenci v exportu zachované shody. Do výběru rozsahu a shod je potřeba
   zahrnout vztah rodiče a dílčí vazby s ohledem na hledanou fázi a cestu.
2. **Ověření rozsahu původních hodnot opakovaně prochází evidenci pod zápisovým zámkem.**
   `OpenSession` volá dotaz na `IndexOmittedValues` v transakci `FeedCatalog.Use`, která nejdřív
   zapisuje připnutí generací. Prefix primárního klíče dohledá generaci těla, ale pole a fáze se
   filtrují až nad nalezenými řádky. Pokud existuje jen vynechaný výsledek Join, hledání v původních
   hodnotách musí pro každou takovou vazbu projít celou evidenci. V syntetickém SQLite vzorku
   s 250 000 řádky jedné generace a 64 poli trval samotný dotaz 30,5 s CPU (37,1 s uplynulého času).
   Celý průchod může blokovat další zápisy v katalogu. Zjištění dostupnosti má být omezené a zrušitelné
   a má probíhat mimo zápisovou transakci pro připnutí.

##### Ostatní zjištění

- F2 a jeho zastaralé očekávání jsou doložené výše. Rozsah sestavení zahrnuje i Kalendář a sdílené
  ovládací prvky, protože změna `FluentComboBox` může ovlivnit další moduly.
- F3 v testu ruční volby cesty volá první položku stromové nabídky. Ta už v `main` rozbaluje uzel.
  Akce „Použít jako cestu k záznamům“ je v jiné položce. F3.1 kontroluje rekonstruované XML ihned
  po přepnutí záložky, ačkoli se stránka načítá asynchronně. Kód obou testů, stromu a vykreslení
  XML je proti `main` shodný.
- Výkonnostní scénář G2 končí ještě před měřením. Sestavuje pravidla `NonBlank` a `Format` s omezením
  znaménka určeným pro numerická pravidla a katalog vrací `InvalidRuleParameters`. Testovací
  konfigurace i kontrola parametrů pravidla jsou proti `main` shodné. Funkční G2 i G2.1 prošly.
- Migrace 12 → 13 → 14 přidává tabulky a retenční triggery ve stávající transakci, zachovává revize
  a stará těla záznamů. Zpětné otevření katalogu v14 vydáním pro v12 je nepodporované. Ověření probíhá
  na syntetických katalozích. Soubory a nastavení ze skutečného profilu se k migraci nepoužily.
- Audit vynechání v bezpečné kopii uvádí identifikátory a číselné údaje bez selektoru, URL a obsahu feedu.
  Kontrola 119 textových souborů z diffu našla jediný vzor připomínající přihlašovací údaj. Patří do
  negativního testu importu s výslovně syntetickým údajem na `example.org`. Všech 51 snímků etapy
  pochází z testovacích scénářů a PNG nemají textová ani EXIF metadata. Záznamy a exporty z ověření
  používají syntetické feedy.
- Výchozí šířka sloupců v detailu kandidátů zkracuje stav a diagnostiku, i když má dialog volnou
  šířku. Záznam zůstává dostupný a akce výběru vynechaného kandidáta je správně zakázaná. Jde o
  čitelnost dialogu.

#### Návrh verzí k odsouhlasení

| Komponenta | Aktuální | Návrh | Důvod |
| --- | --- | --- | --- |
| XML Feed Explorer | 0.4.0 | **0.5.0** | Nové pracovní postupy, měření a politika vynechání včetně samostatného schématu katalogu v14. |
| XmlWorker | 0.3.0 | **0.4.0** | Nové měření a diagnostika přes soukromý protokol. Worker se vydává ve dvojici s odpovídajícím hostitelem. |
| Shell | 0.4.0 | **0.4.0** | Samotný Shell a jeho modulové API se proti aktuálnímu `main` nemění. Sestavení zahrne Kalendář 0.2.0 a Image Converter 0.4.1. |

`XmlProcessing`, `XmlFeeds` a `RadimHub.Controls` jsou součástí společného sestavení. Jejich samostatné
vydání se v tomto schvalovacím kroku nepředpokládá.

#### Nově naměřená finální regrese

- XML zpracování prošlo 11/11. XML Feeds prošel 40/40 funkčních scénářů. Sady zahrnují získávání
  snapshotů a jejich retenci, zabezpečení zdrojů, obnovu po pádu, mapování a kompatibilitu revizí,
  indexování a vyhledávání, analytiku, CSV a XLSX a scénáře `workflow-mapping`, `v6a`,
  `v6b-policy`, `v6b-worker`, `v6b-index` a `v6c`. Migrace 12 → 14 prošla ve `v6a`.
  `v6b-index` ověřil i přechod 13 → 14 se zachováním aktivní generace, vynechání a retenci.
- Výkonnostní běhy G1, G3 a G4/G5 prošly. G1 porovnal 36 000 záznamů za 123 s a první stránku načetl
  za 26 ms.
  G3 porovnal historické generace za 4,64 s a časovou řadu načetl za 2,22 s. Časy pocházejí
  ze strojového běhu se souběžnými regresními sadami. Diagnóza výkonnostního scénáře G2 je výše.
  S izolovanou opravou výchozích parametrů syntetického scénáře prošlo měření G2 na 6 000 záznamech
  za 5,05 s a první stránka se načetla za 77 ms. Zdrojový test ve větvi zůstává beze změny.
  G4/G5 zpracoval 10 000 vstupů a ověřil i skutečné exporty CSV a XLSX. Prošlo také měření
  `updates-bench` s 1 000 záznamy a různými podíly změn.
- Shell a sdílené funkce prošly 60/61. Jediné selhání je obrazová kontrola nezměněného motivu
  Image Converteru. Kód této kontroly, motivu a jeho vykreslení není v diffu proti `main`.
- Kalendářová data prošla 37/37. První běh UI prošel 38/40. Při cíleném opakování kontrola fokusu
  výsledku hledání prošla. Test rychlosti pro 5 000 poznámek znovu překročil práh (medián/max. změny týdne 291/382 ms).
  Žádná změna ve zdrojích Kalendáře proti aktuálnímu `main` není součástí XML etapy.
- Image Processing prošel 169/169, Image Downloading 9/9. Image Batch prošel 36/39. Dvě selhání se
  týkají symbolických odkazů, v prvním vrací Windows nedostatečná oprávnění (1314). Selhání C3
  nastává při registraci DragDrop z vlákna mimo STA. Příslušný testovací a produkční kód je proti
  `main` beze změny.
- Průchod `RADIMHUB_V6C_FINAL` prošel při 96 DPI. Ověřil Duplicity, párování dvou generací,
  časovou historii a kandidáty obohacování s vynecháním ve světlém i tmavém motivu. Historie ukazuje
  nejistou hodnotu při nulovém počtu skutečných změn. Vynechaného kandidáta nelze použít. Snímky
  `final-6c-*` jsou v adresáři evidence etapy. Oba monitory poskytují 96 DPI, vyšší DPI je neověřené.
- Prošly UI průchody F2.1, F4, F4.1, F5, F5.1, F6 včetně restartu, F6.1, F6.2, G1 po opakování,
  G2, G3, G3.1, G4/G5, G4.1/G5.1, G6.2, H1, H2.1 s migrací rozvržení a restartem, H3 včetně
  restartu, UX-005 včetně restartu, 5B,
  V6A, V6B a V6C. První běh G1 dostal ze schránky prázdný XML stream. Při opakování prošel celý
  scénář včetně kopírování identity a hodnot. G4.1/G5.1 a G6.2 původně očekávaly prázdný text
  u nevybrané hodnoty. Po změně očekávání na schválenou pomlčku vedle značky konfliktu oba prošly.

Starší výsledky etap slouží jako kontext. Předchozí benchmarky s velkými externími vzorky
a distribuční kvalifikace se do nově naměřené regrese nezapočítávají.

#### Schválené opravy po závěrečné kontrole

Uživatel schválil začlenění `main` na `9cd670a` s Image Converterem 0.4.1 a obě blokující opravy.
`main` je ve větvi od `4642171`. Změněné soubory obou větví se nepřekrývaly a sloučení proběhlo bez
konfliktu. Izolovaná publikace Release pro Windows x64 prošla. V sestavení je Image Converter 0.4.1
a Kalendář 0.2.0.

- Rozsah vyhledávání nyní zahrnuje dílčí vazby pod rodičovským polem a respektuje kategorii i kanonickou
  cestu. Vynechaný výskyt změní hromadnou neshodu na neověřenou. Export přiřadí důkaz podle rodičovského
  pole a cesty připnuté revize. Původní hodnota zůstává v datovém sloupci a evidence v diagnostice.
  Vynechaný výsledek Join se vztahuje pouze k interpretované hodnotě.
- Ověření původních hodnot prochází evidenci každé připnuté generace společně pro všechna relevantní
  pole. Běží v časově omezené a zrušitelné čtecí transakci poté, co zápis připnutí skončí. Ověřuje
  příslušnost těla k připnuté generaci. Schéma katalogu zůstává v14.
- V testu `search-omissions-perf` mělo 64 vazeb v syntetickém katalogu 250 000 vynechaných výsledků
  Join. Otevření vyhledávání původních hodnot včetně připnutí a kontroly trvalo 144, 196 a 221 ms
  (94–141 ms CPU). Test ověřil i nalezení výjimky typu Source na konci evidence, vyloučení těla mimo
  generaci a žádné zanechané připnutí po předem zrušeném požadavku. Původních 30,5 s CPU výše je měření samotného SQL
  z předchozí syntetické reprodukce.
- Prošly `search-omissions`, `index-search`, `f5`, `h2`, `g51`, `v6b-index` a `v6c`. Nový scénář
  používá skutečný worker a zapsaný CSV soubor. Kontroluje hromadnou neshodu, filtry cesty a kategorie,
  oddělené zachování sousední hodnoty i rozdíl mezi původní hodnotou a výsledkem Join.
  Prošel také UI průchod F5 v izolovaném sestavení včetně zobrazení hromadného hledání a pokrytí
  indexu při 96 DPI. Úplná regrese a vyšší DPI se v této opravě neopakovaly. Pro ověření na jiném
  počítači je nutné nové izolované sestavení.

#### Schválené verze a ověřovací sestavení

Uživatel schválil XML Feed Explorer 0.5.0, XmlWorker 0.4.0 a Shell 0.4.0 na pracovní větvi.
Při ověření před sestavením byl živý `origin/main` stále na začleněném commitu `9cd670a`.
Uživatel se u obnovitelného testovacího feedu rozhodl zálohu vynechat a potvrdil jednosměrnou
migraci katalogu v12 → v14. Před publikací bylo ověřeno, že RadimHub i XmlWorker jsou ukončené.

Release pro Windows x64 z commitu `039596d` je v `artifacts/current` a je připravený
k vyzkoušení spuštěním `artifacts/current/RadimHub.Shell.exe`. Publikace obsahuje 224 souborů
bez ladicích symbolů a XmlWorker má vlastní runtime v podadresáři `XmlWorker`.
V publikovaných souborech byly ověřeny verze Shell 0.4.0, Kalendář 0.2.0, Image Converter 0.4.1,
XML Feed Explorer 0.5.0 a XmlWorker 0.4.0. Test `Independent module versions and API compatibility`
prošel (1 úspěšný, 0 neúspěšných). Předchozí kontrola verzí v `.csproj`, changelozích,
přehledu verzí a roadmapě také prošla.

Vyšší DPI zůstává neověřené. RadimHub se při ověřování sestavení nespouštěl a migrace
uživatelova katalogu zatím neproběhla. `artifacts/current` je lokální výstup a na jiném
počítači je potřeba nové sestavení.

#### Sloučení do `main`

- Uživatel vyzkoušel sestavení z `artifacts/current` (commit `039596d`; sloučený stav se od něj liší jen
  dokumentací) a potvrdil, že vše funguje. Sloučení do `main` schválil 3. 12. 2026.
- Před sloučením byl živý `origin/main` na `9cd670a` a větev ho obsahovala. Sloučení
  `a1b1fd2` se `--no-ff` vytvořilo merge `f9c242e` („Merge approved XML Feed Explorer 0.5.0 workflow
  refinement“), jehož strom je shodný s větví. Push do `main` proběhl.
- Ověření na `main` (nově naměřené): sestavení celého `RadimHub.slnx` v Release bez chyb a varování,
  `RadimHub.Tests --only "Versions|version"` 5/5. Další testy se neopakovaly, protože sloučení obsah
  větve nemění.
- `artifacts/current` se neměnil, odpovídá sloučenému stavu.
- **Zbývá:**
  - ověření při vyšším DPI 125–200 % (oba dostupné monitory mají 96 DPI);
  - evidovaná selhání širší regrese, která nesouvisejí s etapou:
    - obrazová kontrola artworku Image Converteru (Shell 60/61);
    - starý test F2 čekající na zrušené modální okno „Politika feedu“;
    - Image Batch 36/39 (symbolické odkazy bez oprávnění 1314, DragDrop mimo STA);
    - Kalendář: UI testy závislé na fokusu a práh rychlosti při 5 000 poznámkách;
  - plná kvalifikace Release Candidate podle etapy H.
