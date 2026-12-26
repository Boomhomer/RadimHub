# Memoir 0.2.0 — Editor & Workspace (MEM-EW)

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** rozsah, testy a akceptace schváleny 25. 12. 2026; **vydáno 26. 12. 2026 jako Memoir 0.2.0**, viz Stav předání.  
**Základ:** vydaný Memoir 0.1.1 (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-editor-workspace`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.2.0 (MEM-EW): moderní pracovní prostředí a profesionální psaní. Rozsah, testy a akceptace jsou schválené níže; vydání se schvaluje samostatně.


## Schválený rozsah 0.2.0 (25. 12. 2026)

Radim 25. 12. 2026 schválil rozsah, testy a akceptaci níže. Kde se liší od původního návrhu MEM-EW dále v dokumentu, platí tato část. Porovnáno s kódem Memoiru 0.1.1 na `main` 4d0aa1a. Schválení nezahrnuje vydání.

**Kde se programuje:** Memoir 0.2.0 programuje agent ve VS Code na uživatelově PC podle zadání S10, nikdy současně s Mastermindem 0.7.0 ([AGENTS.md](../AGENTS.md), sekce Střídání agentů). Sloučení a vydání se schvalují zvlášť.

**Změna rozsahu 26. 12. 2026:** Radim schválil tři úrovně navigace **blok, téma, podstránka** už pro 0.2.0 (S3 bod 8 a S5) a [nové, lehčí makety](design/memoir-020) (S3 body 9 a 10). Nahrazují makety z 25. 12. 2026.

### S1. Záměr

Jeden uživatel, lokální poznámky, řádově jednotky bloků, desítky stránek a nejvýš asi 30 poznámek na stránce. Typický scénář: napsat formátovanou stránku shora dolů, přidat k ní checklist a lístek, přepnout na nástěnku, rozmístit poznámky a vrátit se zpět, aniž se cokoli ztratí.

### S2. Co ukázalo porovnání plánu s kódem

| Zjištění | Důsledek pro 0.2.0 |
|---|---|
| `MemoirDocument.FromJson` neznámá pole tiše ignoruje. Verze 0.1.1 by nové údaje ve schématu 1 při dalším uložení zahodila. | **Je nutné schéma 2.** Verze 0.1.1 vyšší schéma už dnes odmítne a soubor nepřepíše, takže downgrade je bezpečný bez další práce. |
| Záloha má `PayloadVersion = 1` a neznámá pole odmítá. | Payload 2 s převodem z verze 1. `BackupAdapter.Create` už převod umí a Calendar jej používá; stejný převod musí použít i obnova. Backup ani Restore není třeba měnit. |
| `NoteBlock.ApplyColors` obarví při každé změně motivu a při každém obnovení pohledu celý text jednou barvou. | Barva textu by zmizela. Tuto část je nutné změnit dřív, než se barvy přidají. |
| Stejná metoda volá `ClearUndo`. Spouští ji i návrat na záložku Memoiru (`VisibleChanged`). | Historie psaní se dnes ztrácí při pouhém přepnutí záložky. Obnovení pohledu nesmí nezměněný text přebarvovat. |
| `ToggleStyle` použije při smíšeném výběru výchozí písmo editoru. | Tučné by srovnalo i různé velikosti, tedy nadpisy. Formátování musí měnit jen zvolenou vlastnost (`EM_SETCHARFORMAT` s maskou). |
| `RichTextBox` nemá v .NET vlastnost pro číslovaný seznam. | Malé volání `EM_SETPARAFORMAT`. Nový textový engine není potřeba. |
| Pořadí v `page.Notes` je pořadí vzniku a poloha X/Y se ukládá zvlášť. | Pořadí v seznamu lze použít přímo jako čtecí pořadí. Nové pole není potřeba a poloha na nástěnce zůstane nedotčená. |
| Domů používá stejný `NoteBlock` a řadí připnuté poznámky podle dokumentu. | Checklist bude na Domů fungovat přímo. Přerovnání stránky změní i pořadí na Domů. |

### S3. Schválený rozsah

**Nutné**

1. **Dva režimy stránky.** Nástěnka jako dosud. Stránka jako svislý sloupec přes rozumnou šířku, výška poznámky se řídí obsahem, řazení nahoru/dolů tlačítkem i klávesnicí. Režim se pamatuje u každé stránky; stávající stránky zůstanou nástěnkou a nové začnou jako Stránka.
2. **Checklist** jako třetí typ poznámky. Položky mají ID, text a stav; Enter přidá další, mezerník zaškrtne, položky lze řadit. Hledání prochází i jejich text. Funguje také na Domů.
3. **Formátování:** tři úrovně textu (nadpis, podnadpis, text), velikost, barva textu a zvýraznění z pevné palety čitelné ve světlém i tmavém motivu, odrážky, číslování, zarovnání. Odkaz `http/https` se otevře přes Ctrl+klik. Vkládání zůstává jen jako prostý text.
4. **Undo/Redo.** Při psaní nativní historie editoru. Pro přidání, smazání, přesun, velikost, barvu, řazení a checklist historie stránky v paměti, do ukončení aplikace. Smazání poznámky půjde vrátit; mazání stránek a bloků zůstává s potvrzením.
5. **Pracovní plocha:** sbalitelná navigace (jeden panel), soustředěný režim, zapamatované rozložení. Ukládá se do samostatného malého souboru mimo poznámky a mimo zálohu.
6. **Přesun a kopie poznámky** na jinou stránku. Přesun zachová ID a připnutí, kopie dostane nové ID a připnutá nebude.
7. **Schéma 2 a payload 2**, viz bod S5.
8. **Tři úrovně: blok, téma, podstránka.** Téma je běžná stránka s vlastním obsahem, pod kterou lze vložit podstránky a sbalit je. Hlubší zanoření není. Podstránky lze řadit, přesunout pod jiné téma nebo povýšit na téma. Přesun tématu do jiného bloku bere podstránky s sebou, jeho smazání je po potvrzení s uvedeným počtem smaže také. Téma, které má podstránky, nelze vložit pod jiné téma. Dnešní stránky se stanou tématy beze změny.
9. **Lehčí vzhled**. Jeden navigační panel se stromem a hledáním místo dvou, úzký horní řádek s cestou a přepínačem Stránka/Nástěnka. Na Stránce plynou poznámky pod sebou bez rámečků, barvu má jen lístek jako pruh vlevo. Formátovací lišta se ukáže u označeného textu a nesmí převzít fokus editoru. Na Nástěnce je dole lišta s vložením poznámky a mřížkou.
10. **Vkládání znakem `/`** na prázdném řádku: text, nadpis, odrážky, číslování, checklist, lístek. Totéž nabídne tlačítko plus. Jinde zůstane `/` obyčejným znakem a Esc nabídku zavře.

**Užitečné, součást rozsahu:** přichytávání k mřížce na nástěnce, zapínatelné.

**Volitelné, odloženo:** výběr více poznámek se zarovnáním a rovnoměrnými rozestupy, zoom, pravý inspektor, nový společný katalog ikon Design Kit. Zarovnání a rozestupy jsou v původním Definition of Done, jejich odložení je tedy skutečná změna plánu.

**Mimo rozsah:** média, přílohy, tabulky, kreslení, šablony, historie verzí, vazba na Calendar, změny Shellu.

### S4. Kam patří odložené nápady

Návrh zařazení. Zapsáno také v [ROADMAP](ROADMAP.md). Každá verze se dál schvaluje samostatně.

| Nápad | Kam | Proč |
|---|---|---|
| Výběr více poznámek, zarovnání a rovnoměrné rozestupy | 0.3.0 | Naváže na mřížku a historii změn z 0.2.0. Hromadná akce pak bude jeden krok Zpět. |
| Zoom nástěnky | 0.3.0 | Samostatná úprava zobrazení, uložené polohy se nemění. |
| Pravý inspektor | 0.4.0 | Smysl získá s obrázky a tabulkami, které mají více vlastností. |
| Společný katalog ikon | [samostatná etapa](ICON_CATALOG_PLAN.md) před 0.4.0 | Rozhodl Radim 25. 12. 2026: využijí ho všechny moduly. |

Čísla verzí v této části platí po přečíslování z 26. 12. 2026. Plány 0.4.0 (média), 0.5.0 (znalosti) a 0.6.0 (Calendar) zůstávají beze změny obsahu, jen 0.4.0 přibere uvedené položky.

### S5. Data

- `schema: 2`. Stránka dostane `mode` (`board`/`page`, chybějící znamená `board`), poznámka typ `checklist` a `items[]` s `id`, `text`, `done`. U checklistu se `text` odvozuje z položek kvůli hledání.
- Stránka dostane volitelné `parentId`. Chybí-li, je tématem; jinak ukazuje na téma ve stejném bloku, které samo `parentId` nemá. Seznam `pages` zůstává plochý a jeho pořadí určuje pořadí témat i podstránek pod nimi, takže hledání, připnutí a slučování po blocích se nemění. Neplatný, cizí nebo hlubší odkaz validace odmítne. Stejné pole nese payload 2.
- ID položek jsou jedinečná jako ostatní ID. Návrh limitu: 500 položek na checklist, 1 000 znaků na položku.
- Čte se schéma 1 i 2. Pouhé otevření soubor nepřepíše; schéma 2 vznikne až prvním uložením změny.
- **Po prvním uložení už soubor neotevře k úpravám Memoir 0.1.1.** Před aktualizací proto udělat Backup V2. Automatická kopie starého souboru není součástí rozsahu.
- **Automatické zálohy:** uložený plán si pamatuje verzi payloadu každého modulu (`AutomaticBackups.CheckSelection`). Obsahuje-li Memoir, po přechodu na payload 2 se nespustí, dokud uživatel jednou nestiskne Uložit nastavení v Nastavení › Zálohování › Automatické zálohy. Ověřeno 26. 12. 2026 (blok D), uvést při vydání.
- Payload 1 se při obnově převede na 2. Starší RadimNexus zálohu s payloadem 2 u Memoiru odmítne.

**Odchylky nového vzhledu od společných pravidel**: v postranním panelu nebude velký artwork podle [designového standardu](MODULE_DESIGN_GUIDELINES.md), zůstane na prázdném stavu a na kartě Domů. Ctrl+K hledá v Memoiru; až vznikne hledání napříč moduly (RH-017), zkratka přejde na něj.

### S6. Postup

Každý blok končí použitelnou aplikací.

| Blok | Obsah |
|---|---|
| A | Schéma 2, payload 2 a převod. Makety jsou schválené. |
| B | Strom blok, téma, podstránka, režimy, řazení, přesun a kopie, soustředěný režim, mřížka. |
| C | Oprava přebarvování a Undo, potom formátování s lištou u textu, checklist, vkládání znakem `/` a historie stránky. |
| D | Domů, zálohy, závěrečné ověření a kandidát. |

V bloku C záleží na pořadí: barvy ani Undo nelze spolehlivě postavit na současném `ApplyColors`.

### S7. Testování

- Izolovaný profil, syntetická data: 3 bloky, 10 stránek, 20 různých poznámek a jedna stránka s 30 poznámkami. Starý soubor schématu 1 s připnutou poznámkou.
- Nejvýš 10 minut cíleného ověření na blok a 15 minut na závěr, bez sestavení. Spouštět `RadimHub.Tests --memoir` a nové testy.
- Nové testy: podstránky (řazení, sbalení, přesun, povýšení, smazání tématu, neplatný `parentId`), převod 1 → 2 a odmítnutí vyššího schématu, přepínání režimů beze změny polohy, checklist po restartu a na Domů, smíšené formátování, barvy po změně motivu, Undo/Redo včetně přepnutí záložky, selhání zápisu, záloha a obnova payloadu 1 i 2 včetně sloučení.
- Snímky skutečného editoru: světlo/tma, běžné a minimální okno, 100 a 150 % DPI.
- Bez benchmarků. Plná regrese jednou před vydáním podle AGENTS.md; je součástí schváleného rozsahu.

### S8. Akceptace

- [x] Hlavní scénář z bodu S1 projde v aplikaci včetně restartu, bez ztráty obsahu, polohy i pořadí.
- [x] Soubor z 0.1.1 se otevře se všemi poznámkami, polohami a připnutím. Neúspěšný zápis zachová poslední platný soubor.
- [x] Formátování mění jen zvolenou vlastnost a barvy přežijí změnu motivu.
- [x] Undo/Redo vrátí každou operaci z bodu S3.4 jedním krokem a historie přežije přepnutí režimu i záložky.
- [x] Checklist jde upravit v Memoiru i na Domů nad stejnými daty.
- [x] Záloha 0.1.1 i nová záloha se obnoví nahrazením i sloučením.
- [x] Téma s podstránkami přežije restart, přesun do jiného bloku i zálohu a obnovu.
- [x] Vzhled odpovídá schváleným maketám.

### S9. Co bylo při plánování ověřeno

Přečten kód Memoiru, jeho testy a rozhraní záloh. Současný `main` se sestaví v Release bez varování. Testy Memoiru při plánování neproběhly a zjištění v bodě S2 vycházejí ze čtení kódu, ne ze spuštěné aplikace.

### S10. Zadání pro agenta ve VS Code

**Cíl:** použitelný Memoir 0.2.0 podle S1 až S8 a [maket](design/memoir-020). PNG ukazují cílový vzhled, HTML vedle nich obsahuje přesné rozměry a barvy. Makety zobrazují jen plochu Memoiru bez hlavičky Shellu. Původní návrh MEM-EW níže slouží jen jako pozadí.

**Před začátkem**

- Přečíst AGENTS.md a tento plán. Ověřit, že na PC neběží jiná práce, například Mastermind 0.7.0.
- Pracovat na větvi `feature/memoir-editor-workspace` z aktuálního `main`. Pull, commit a push jen v rozsahu, který Radim povolí v zadání.
- Měnit jen `src/Modules/Memoir`, jeho testy a tento dokument, případně registraci testů v `tests/RadimHub.Tests/Program.cs`. Je-li nutné změnit Shell, Backup, Restore, sdílené Controls nebo VisualIdentity, zastavit se a zeptat.
- Verzi, CHANGELOG, INDEX, ROADMAP a MODULE_VERSIONING neměnit před schváleným vydáním.

**Na co si dát pozor**

- `NoteBlock.ApplyColors` dnes přebarvuje celý text a maže Undo, a to i při návratu na záložku. V bloku C opravit jako první.
- Motiv se mění bez zápisu do dokumentu. Barvy z palety potřebují světlou i tmavou podobu, uložená poznámka se přepnutím motivu nesmí označit jako změněná.
- Na Stránce určuje výšku poznámky obsah. Uložená šířka, výška a poloha z Nástěnky se tím nesmí změnit.
- Přepnutí režimu ponechá stejné editory, jinak se ztratí nativní Undo.
- Všechny nové příkazy respektují režim jen pro čtení, zmrazení při obnově a společnou `MemoirSession`.
- Domů používá stejný `NoteBlock`. Karty tam zůstanou v rámečku a checklist se v nich musí dát zaškrtnout.
- Payload 1 převádět stejně jako `CalendarTransfer.Upgrade` a použít převod i v `MemoirRestoreTarget`.

**Postup:** bloky A až D z bodu S6. Po každém bloku sestavit, cíleně ověřit do 10 minut, aktualizovat „Stav předání“ a ukázat výsledek. Po bloku B dodat snímky skutečné aplikace, ať jde vzhled doladit dřív než na konci.

**Ruční ověření na Windows** (nad izolovanými daty, výsledky PASS, FAIL nebo NOT RUN)

1. Otevřít kopii souboru z 0.1.1. Bloky, stránky, polohy a připnutí sedí, soubor se pouhým otevřením nezmění.
2. Vytvořit blok, téma a dvě podstránky. Sbalit, přeřadit, povýšit podstránku, přesunout téma do jiného bloku, restartovat.
3. Napsat stránku s nadpisem, seznamem, barvou a zvýrazněním. Přepnout motiv, záložku a režim. Text, barvy, polohy i Undo zůstanou.
4. Vložit přes `/` každý typ poznámky. Ověřit, že `/` uprostřed textu, například v datu, nabídku neotevře.
5. Checklist upravit v Memoiru i na Domů, bez ztráty rozepsaného textu.
6. Nasimulovat chybu zápisu. Text zůstane a stav uložení ji ukáže.
7. Zálohovat a obnovit nahrazením i sloučením, včetně zálohy vytvořené ve 0.1.1.
8. Automatické zálohy s Memoirem: ověřit, zda se po přechodu na payload 2 zastaví, dokud se jejich nastavení znovu neuloží (S5).
9. Otevřít nový soubor v 0.1.1. Aplikace ho odmítne a nepřepíše.
10. Snímky: světlo/tma, běžné a minimální okno, 100 a 150 % DPI.

**Kandidát:** podle AGENTS.md do `artifacts/candidates/memoir/app`, data vedle v `data`:

`dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained true -p:MastermindCandidate=true -o artifacts/candidates/memoir/app`

Přepínač slouží k oddělení dat, název okna proto uvede Mastermind. Před spuštěním ověřit, že aplikace opravdu používá složku `data`, ne ostrý profil.

**Konec:** splněné body S8, plná regrese podle S7, závěrečný report v tomto dokumentu. O sloučení a vydání rozhodne Radim.

# Původní návrh MEM-EW

## 1. Výchozí stav a cíl

Memoir 0.1.1 je lokální editor bloků, stránek a volně rozmístitelných textových poznámek/lístků, s RTF, prostým textem pro hledání, automatickým ukládáním, Domů a Backup V2. `memoir.json` schema 1 (notebooks/pages/notes, stabilní GUID, logická geometrie 96 DPI, pinned) je jediný zdroj. `MemoirSession` sdílí modul a Domů, ukládá přes DocumentFile a společnou writer bránu. Zachovat tento princip a ověřit skutečný kód; nepřepsat celý editor. Náročnost orientačně 6/10.

## 2. MEM-EW-01 — Pracovní prostředí

- Profesionální desktopový editor: vlevo kompaktní navigace bloků a stránek, uprostřed dominantní pracovní plocha, kontextový inspektor jen pokud pomáhá; sbalitelné panely a pamatovaný layout, přístupné ovládání klávesnicí. Bez dekorativních údajů, bez redesignu Shellu.
- Jednotná galerie vlastních typů bloků, textová hierarchie a kompaktní příkazy (nový blok, stránka, vyhledat, vložit, formátovat, režim zobrazení). Předem připravit originální SVG referenční makety světlo/tma, běžné/minimální okno podle [Design Kitu](RADIMNEXUS_DESIGN_KIT.md); na [společný katalog ikon](ICON_CATALOG_PLAN.md) 0.2.0 nečeká, vytvoří jen minimální skutečně potřebnou sadu ikon. Vlastní artwork Memoiru a limetkový akcent zachovat.
- Soustředěný režim skryje navigaci a nepodstatné ovládání, nevytváří druhé okno ani druhý editor. Sticky Notes zůstanou barevné, kompaktní a editovatelné.
- Rychlé přidání poznámky, přímá editace, viditelný stav uložení a chyba zápisu. Neztrácet rozepsaný text přepnutím panelu/režimu.

## 3. MEM-EW-02 — Stránkový a nástěnkový režim

- Nástěnka: dosavadní volná poloha bloků, drag přes úchyt, změna rozměru, volitelná mřížka/snap, zarovnání hran a rovnoměrné rozestupy více vybraných bloků. Výběr, pan/scroll a přiměřený zoom nebo logické měřítko podle UI prototypu; bez nechtěného posunu při psaní.
- Stránka: souvislé svislé čtení/psaní, řazení bloků (přesun nahoru/dolů nebo drag/drop), rozumná šířka textu a kompaktní mezery; nikoliv view, které uživatele nutí ručně rozmísťovat každý odstavec.
- Oba režimy používají stejné ID poznámek a obsah. Volnou geometrii ukládat odděleně od čtecího pořadí, žádné zničení pozic při přepnutí. Nová poznámka v každém režimu získá platnou pozici i pořadí. Přepnutí je nedestruktivní, příp. výchozí režim per stránka podle dohodnutého kontraktu.
- Podporovat přesun/kopii bloků v rámci stránky a mezi stránkami; kopie nová ID, přesun původní ID a připnutí zachová. Schránka textu zůstává bezpečná.

## 4. MEM-EW-03 — Formátování a checklisty

- Využít existující RichTextBox tam, kde stačí; nadpisy, odstavcové styly, velikost písma, barva textu/zvýraznění, číslovaný seznam, odrážky, zarovnání, tučné/kurzíva/podtržení a odkazy jako bezpečný text. Přehledná kontextová lišta se stavem výběru (smíšené hodnoty nezměnit bez pokynu). Náročný nový textový engine nepřidávat preventivně.
- Checklist je editovatelný seznam položek s vlastním ID, textem a checked stavem, ne pouhý znak ve formátovaném textu. Přidat/odebrat, řadit, zaškrtnout přímo myší/klávesnicí. Má být čitelný i na Domů, pokud připnutý; pro nepodporované rozšířené typy jasná karta s odkazem.
- Undo/Redo pro smysluplné operace: formátování, změna textu, checklist, přesun/velikost, přidání/odstranění. Oddělit nativní historii rozepsaného textu od doménového příkazu bez dvojího záznamu. Jedna hromadná akce = jeden krok. Zachovat historii při přepnutí pohledu v rámci relace; persistentní historie verzí je až 0.4.0.
- Hledání zůstává přes čitelný text, nikoliv RTF; odvodit indexované texty checklistu, bezpečně zpracovat diakritiku a výsledky. Nezavádět externí HTML/skripty/objekty při vložení.

**Akceptace:** uživatel napíše formátovanou stránku, přidá checklist a sticky note, přepne do nástěnky a zpět bez ztráty obsahu/pozice, přerovná bloky, Undo/Redo a restart zachovají data. Domů a Memoir upravují stejný stav bez ztráty rozepsaného textu.

## 5. MEM-EW-04 — Ukládání, kompatibilita a kvalifikace

- V A určit nejmenší bezpečné rozšíření schema 1 pro pořadí, typ checklistu a režim stránky. Pokud dřívější čteč může nové údaje zahodit, zvolit verzované schéma s bezpečným odmítnutím downgrade; zachovat původní soubor při selhání. Aktualizovat MemoirTransfer podle skutečného kontraktu včetně merge/replace, ID a pinned. Žádné libovolné rozšíření RTF nebo neomezené velikosti.
- Stávající automatické ukládání a freeze/restore/lifecycle nepřerušit. Ukládat přes jedinou session a writer bránu, per-page UI stav oddělit od obsahu, chyby viditelné.
- Reprezentativní dataset: 3 bloky, 10 stránek, 20 různých poznámek, jedna stránka s 30 bloky; starý schema-1 dokument včetně pinned; změna z Domů, selhání zápisu, přepnutí režimu/Undo a skutečný Backup V2 publish/restore + slučování, pokud dotčeno. Srovnat otevření a psaní se stejnou fixture.

| Checkpoint | Obsah |
|---|---|
| A | audit Memoir 0.1.1, UI makety a skutečný model formátování |
| B | MEM-EW-01/02 — moderní editor a oba režimy |
| C | MEM-EW-03 — formátování, checklist, Undo/Redo |
| D | MEM-EW-04 — kompatibilita, Domů, Backup V2 a kvalitativní ověření |

Mimo rozsah: média/přílohy/tabulky/kreslení (0.4.0), znalostní funkce (0.5.0), Calendar (0.6.0), cloud, synchronizace a nový univerzální engine.

## Definition of Done

- [ ] Reálný editor obou režimů odpovídá odsouhlaseným vizuálním podkladům.
- [ ] Formátování, checklisty, přesuny a Undo/Redo fungují bez změny nesouvisejících vlastností.
- [ ] Staré dokumenty, nové poznámky i připnutí přežijí načtení, ukládání a zálohu/obnovu; downgrade je bezpečný.
- [ ] Ověřená odezva, skutečné UI snímky, relevantní regrese a kandidát.

## Práce, ochrana dat a vydání

- Před zahájením načíst aktuální AGENTS.md a report předchozí etapy, ověřit vzdálenou větev, Git status a souběžnou práci. Bez souhlasu další klon/worktree ani pull. Po schválení pracovat plynule po blocích, vždy sestavit, cíleně ověřit, dokumentovat a commit/push dle oprávnění.
- Používat syntetické izolované profily, ne ostré poznámky. Při chybě zápisu zachovat poslední platná data a neuložené změny; nespouštět destruktivní testy nad produkčním profilem. U změny kontraktu zajistit bezpečnou migraci, skutečný round-trip záloh a odmítnutí nebezpečného downgrade zápisu.
- Cílené ověření do 10 minut na implementační blok (bez buildu), závěrečné relevantní ověření navrženo do 15 minut bez buildu; přesný rozsah před zahájením schválit, případnou nutnou kompletní regresi podle AGENTS.md zahrnout do odsouhlaseného rozpočtu. Neopakovat nedotčené sady. Při změně sdílené komponenty ověřit skutečné konzumenty.
- Vizuální důkazy skutečného editoru, nikoli pouze mockupy: běžné/minimální okno, světlo/tma, logické 100/150 % DPI; skutečný vyšší DPI monitor jen podle dostupnosti. PASS/FAIL/NOT RUN, identita Release win-x64 a ověřený izolovaný kandidát podle aktuálních pravidel. Autorské ověření nenahrazuje nezávislé review.
- Po schválení vydání aktualizovat verzi skutečně dotčených komponent, CHANGELOG, MODULE_VERSIONING, ROADMAP a INDEX, merge/push do main a publikovat celé artifacts/current podle pravidel projektu; při běžící aplikaci nepřerušovat ji násilím. Uklidit jen vlastní dočasné artefakty a větve. 
- Opravit prokázané vady uvnitř rozsahu; nepřidávat nové funkce, složité frameworky nebo další testovací etapy bez souhlasu.

## Stav předání

Větev `feature/memoir-editor-workspace`, základ `main` 493af92, naposledy převzatý `main` 11d8a3e (Controls 0.7.0). Sloučeno do `main` při vydání 26. 12. 2026.

| Oblast | Stav |
|---|---|
| Rozsah, testy a akceptace | Schváleno 25. 12. 2026, makety a tři úrovně 26. 12. 2026 |
| Blok A: schéma 2, payload 2, převod | Hotovo 26. 12. 2026 |
| Blok B: strom, režimy, řazení, mřížka, soustředěný režim | Hotovo 26. 12. 2026, vzhled Radim schválil |
| Blok C: formátování, checklist, vkládání, historie | Hotovo 26. 12. 2026 |
| Blok D: Domů, zálohy, závěrečné ověření, kandidát | Hotovo 26. 12. 2026 |
| Nezávislé review | NOT RUN |
| Vydání Memoir 0.2.0, `main` a `artifacts/current` | Schválil Radim 26. 12. 2026 |

### Blok A

- Schéma 2 a payload 2 podle S5. Schéma 1 obsahující údaje schématu 2 se odmítne, stejně jako payload 1 s novými poli.
- Text checklistu se při každém čtení odvodí z položek. Checklist zatím nejde vytvořit; kdyby ho soubor obsahoval, editor ho do bloku C jen zobrazí.
- Ověření (Release, bez varování): `RadimHub.Tests --memoir` 20 PASS, 0 FAIL, z toho 3 nové testy `MEM-EW-A`. Stejná sada prošla i na nezměněném základu (17 testů).
- Testy s okny nespouštět souběžně, berou si navzájem fokus a `MEM-02B` pak selže. Jednotlivě a v řadě prochází.
- NOT RUN: automatické zálohy s payloadem 2 a otevření nového souboru ve skutečném 0.1.1. Obojí patří do bloku D.

### Blok B

- Jeden panel se stromem blok, téma, podstránka a hledáním (Ctrl+K). Podstránky lze založit, řadit, povýšit, vložit pod jiné téma a přesunout s tématem do jiného bloku. Příkazy jsou v nabídce stránky a po kliknutí pravým tlačítkem ve stromu; tažení ve stromu není.
- Stránka a Nástěnka zobrazují tytéž editory. Přepnutí zachová polohy na nástěnce i nativní Undo. Nové stránky začínají jako Stránka, stávající zůstávají Nástěnkou.
- Úchyt poznámky: tažení přesouvá nebo řadí, kliknutí otevře nabídku (připnutí, nadpis, barva, přesun a kopie na jinou stránku, smazání). Alt+Shift+šipka řadí poznámky i stránky.
- Mřížka 24 px je na začátku vypnutá, body jsou vidět jen při zapnutí. Soustředěný režim: F11, konec Esc nebo tlačítkem.
- Rozložení se ukládá do `memoir-layout.json` vedle poznámek, mimo zálohu. Poškozený soubor znamená výchozí rozložení, novější se nepřepíše.
- Strom upraven po připomínce Radima (úrovně odlišovalo jen odsazení): blok má barevnou dlaždici s ikonou, tučný název a oddělovací linku, téma ikonu stránky, podstránka menší písmo a spojnici s tématem. Otevřená stránka má limetkový proužek, sbalený řádek počet skrytých stránek. Po úpravě prošly testy `MEM-EW-B` a `MEM-01C`.
- Odchylky od maket: vedle „Nová stránka“ je malé tlačítko „Blok“; formátování je do bloku C jen přes Ctrl+B/I/U a Ctrl+Shift+L; checklist ani `/` se zatím nenabízejí.
- Ověření (Release, bez varování): `RadimHub.Tests --memoir` 29 PASS, 0 FAIL, z toho 5 testů `MEM-EW-B` a pořízení snímků. Vizuálně zkontrolováno světlo/tma, okno 1296 × 900 a 840 × 600. Snímky vytvoří `--memoir --screenshots <složka>`.
- NOT RUN: 150 % DPI a ruční ověření podle S10. Obojí patří do bloku D.

### Blok C

- Formátování jde přes TOM, rozhraní vestavěné v RichEditu (`RichText.cs`). Každý příkaz mění jen svou vlastnost a je jedním krokem Zpět. Změna motivu přebarví text na místě, poznámku neoznačí jako změněnou a Undo nechá být.
- Pevná paleta: 6 barev textu a 5 zvýraznění, každá má světlou i tmavou podobu (`MemoirInk`). Barvy mimo paletu, tedy i ty uložené staršími verzemi, se zobrazí jako běžný text.
- Lišta u označeného textu nebere fokus: úroveň, velikost, B/I/U, barva, zvýraznění, odrážky, číslování, zarovnání. Úrovně mají i zkratky Ctrl+1, Ctrl+2 a Ctrl+0. Na Domů lišta není, zkratky tam fungují.
- Odkaz `http/https` otevře Ctrl+klik. V textu není nijak vyznačený, ruka se ukáže až se stisknutým Ctrl.
- Checklist (`ChecklistView`): Enter přidá položku, mezerník zaškrtne vybraný řádek, při psaní Ctrl+mezerník; Alt+šipka nebo tažení za políčko řadí. Prázdná položka se po opuštění zahodí. Domů pracuje se stejnými položkami.
- `/` na prázdném řádku a tlačítko plus nabízejí text, nadpis, podnadpis, odrážky, číslování, checklist a lístek.
- Historie stránky (`MemoirHistory`): Ctrl+Z, Ctrl+Y nebo Ctrl+Shift+Z a nabídka stránky. Drží pořadí všech změn, nejvýš 200 kroků, do ukončení aplikace. Dokud je editor otevřený, vrací psaní po krocích; po odchodu ze stránky nebo zavření záložky vrátí souvislé psaní najednou. Připnutí a přepnutí režimu do historie nepatří.
- Smazání poznámky se už neptá, protože ho lze vrátit. Mazání stránek a bloků se ptá dál.
- Ověření (Release, bez varování): `RadimHub.Tests --memoir` 37 PASS, 0 FAIL, z toho 8 nových testů `MEM-EW-C`. Vizuálně zkontrolována stránka, nástěnka, checklist, lišta a všechny nabídky ve světlém a tmavém motivu, stránka i v minimálním okně.
- NOT RUN: 150 % DPI, vysoký kontrast, čtečka obrazovky a ruční ověření podle S10.

### Blok D a závěrečný report

**Opravená vada:** při měřítku Windows 150 % by se Memoir 0.2.0 neotevřel. Řádek stromu měl lichou výšku a WinForms kvůli tomu strom během vytváření zakládal znovu. Výška je teď vždy sudá, hlídá to nový test. Vydaného 0.1.1 se chyba netýká.

**Zjištění pro vydání**

- **Automatické zálohy:** plán, který obsahuje Memoir, se po přechodu na 0.2.0 zastaví. Nic nepokazí, ale nezálohuje, a zastaví i plány za ním. V Nastavení se přitom dál ukazuje „Zapnuto“; na problém upozorní jen stavová lišta ve chvíli, kdy je záloha splatná. Stačí jednou stisknout Uložit nastavení v Nastavení › Zálohování › Automatické zálohy. Patří to do poznámek k vydání.
- **Návrat k 0.1.1** po první uložené změně není možný. Verze 0.1.1 soubor odmítne, ukáže proč a nepřepíše ho. Před aktualizací udělat zálohu.

**Ověření podle S10.** Dělal ho agent, ne člověk u obrazovky: „test“ znamená automatický průchod skutečným oknem, „0.1.1“ běh se skutečnými knihovnami vydané verze. Všude jen izolovaná syntetická data.

| # | Bod | Výsledek | Jak |
|---|---|---|---|
| 1 | Otevření souboru z 0.1.1 | PASS | 0.1.1: soubor se otevřením nezmění, poznámky, polohy i připnutí sedí |
| 2 | Blok, téma, podstránky, přesun, restart | PASS | test `MEM-EW-B` |
| 3 | Formátování, změna motivu, záložky a režimu | PASS | test `MEM-EW-C` |
| 4 | Vkládání přes `/` | PASS | test `MEM-EW-C` |
| 5 | Checklist v Memoiru a na Domů | PASS | testy `MEM-EW-C` a `MEM-EW-D`, snímky Domů ve čtyřech rozloženích |
| 6 | Chyba zápisu | PASS | testy `MEM-EW-A` a `MEM-02A` |
| 7 | Záloha a obnova nahrazením i sloučením | PASS | 0.1.1: záloha obnovena oběma způsoby; test `MEM-02C` pro novou zálohu s podstránkami a checklistem |
| 8 | Automatické zálohy po přechodu | PASS | 0.1.1 a test `MEM-EW-D`: zastaví se, po uložení nastavení běží |
| 9 | Nový soubor v 0.1.1 | PASS | 0.1.1: odmítnuto, soubor beze změny |
| 10 | Snímky | PASS s výhradou | světlo/tma, běžné a minimální okno; 150 % jen napodobené v procesu |

**Kandidát:** `artifacts/candidates/memoir/app/RadimHub.Shell.exe`, sestavený z ce74c70, data ve vedlejší složce `data` (3 bloky, 10 stránek, jedna se 30 poznámkami). Spuštěn, Memoir se otevřel a zapisovalo se jen do `data`. Titulek uvádí Mastermind a verze zůstává 0.1.1, protože se mění až při vydání. Git ho nepřenáší, na jiném počítači je nutné nové sestavení.

**Regrese** (Release, sestaveno bez chyb a varování)

| Sada | Výsledek |
|---|---|
| Po sloučení `main` 11d8a3e: `RadimHub.Tests --memoir`, výchozí sada, `--icon-catalog` | 36/36, 81/81, 7/7 PASS |
| Po sloučení: Kalendar, ImageBatch, Backup.Compatibility | 85/85, 42/42, 4/4 PASS |
| Po sloučení: `RadimHub.Tests --radimnexus` | 50 PASS, 1 FAIL |
| Po sloučení: `RadimHub.Tests --settings-modernization` | 8 PASS, 1 FAIL |
| Backup, Restore, Archivist | 34/34, 51/51, 228/228 PASS |
| ImageProcessing, ImageDownloading, Profiles, XmlProcessing | 180/180, 9/9, 14/14, 11/11 PASS |
| XmlFeeds, 16 funkčních kontrol | PASS; `b1` selhala pod souběžnou zátěží, samostatně prošla |
| ArchiveProcessing | 48 PASS, 1 FAIL samostatně |

Sady bez označení běžely ze sestavení před sloučením. Na jediném změněném projektu, Controls, nezávisejí.

Zbývající selhání jsou mimo kód této větve a zůstávají neopravená:

- `UI RN-01: placeholders` čeká Singularity mezi plánovanými moduly, `SET-D: O aplikaci` starší počet komponent. Obojí změnil Shell v PLAT-F11 (viz jeho `CHANGELOG.md`), testy se neupravily.
- `Rv01ConflictMovedAndReplaced` v ArchiveProcessing: Windows odepřely přesun složky. Příčina není známá.

Testy potřebují volné místo v dočasné složce. Na disku C ho bylo málo a test automatických záloh kvůli tomu nejdřív selhal, proto běžely s `TEMP` na disku D.

**NOT RUN:** skutečný monitor se 150 % (napodobení nezvětší nativní textová pole), vysoký kontrast, čtečka obrazovky, ruční průchod člověkem, nezávislé review, `RadimHub.Tests --ui` a sady jednotlivých modulů s okny (`--archivist`, `--singularity`, `--image-*`, `--pathfinder-*`), výkonnostní testy XmlFeeds. Větev mění v aplikaci jen Memoir.

**Vydání 26. 12. 2026:** Radim schválil sloučení a vydání. Verze 0.2.0, změny jsou v `CHANGELOG.md` Memoiru. Snímky: `artifacts/screenshots/memoir-020-d`. Další etapa Memoiru zatím není schválená.
