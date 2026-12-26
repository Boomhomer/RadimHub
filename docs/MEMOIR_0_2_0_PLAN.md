# Memoir 0.2.0 — Editor & Workspace (MEM-EW)

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** rozsah, testy a akceptace schváleny 25. 12. 2026; implementace nezahájena.  
**Základ:** vydaný Memoir 0.1.1 (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-editor-workspace`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.2.0 (MEM-EW): moderní pracovní prostředí a profesionální psaní. Rozsah, testy a akceptace jsou schválené níže; vydání se schvaluje samostatně.


## Schválený rozsah 0.2.0 (25. 12. 2026)

Radim 25. 12. 2026 schválil rozsah, testy a akceptaci níže. Kde se liší od původního návrhu MEM-EW dále v dokumentu, platí tato část. Porovnáno s kódem Memoiru 0.1.1 na `main` 4d0aa1a. Schválení nezahrnuje vydání.

**Souběžný vývoj (schváleno 25. 12. 2026):** Memoir 0.2.0 vzniká v cloudovém vlákně projektu RadimHUB na jeho vlastní pracovní větvi, souběžně s Mastermindem 0.7.0. Průběžné commity, push na tuto větev a otevření pull requestu jsou schváleny; sloučení a vydání se schvalují zvlášť. Platí pravidla v [AGENTS.md](../AGENTS.md), sekce Střídání agentů. Zkušební sestavení používá oddělená data (`-p:MastermindCandidate=true`).

**Změna rozsahu 26. 12. 2026:** Radim schválil tři úrovně navigace **blok, téma, podstránka** už pro 0.2.0 (viz S3 bod 8 a S5). Zároveň požádal o lehčí a modernější vzhled. Nové makety nahrazují ty z 25. 12. 2026 a **čekají na schválení**; body označené *(podle nových maket)* platí až po něm.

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
5. **Pracovní plocha:** sbalitelná navigace (původně dva panely, podle nových maket jeden), soustředěný režim, zapamatované rozložení. Ukládá se do samostatného malého souboru mimo poznámky a mimo zálohu.
6. **Přesun a kopie poznámky** na jinou stránku. Přesun zachová ID a připnutí, kopie dostane nové ID a připnutá nebude.
7. **Schéma 2 a payload 2**, viz bod S5.
8. **Tři úrovně: blok, téma, podstránka.** Téma je běžná stránka s vlastním obsahem, pod kterou lze vložit podstránky a sbalit je. Hlubší zanoření není. Podstránky lze řadit, přesunout pod jiné téma nebo povýšit na téma. Přesun tématu do jiného bloku bere podstránky s sebou, jeho smazání je po potvrzení s uvedeným počtem smaže také. Téma, které má podstránky, nelze vložit pod jiné téma. Dnešní stránky se stanou tématy beze změny.
9. **Lehčí vzhled** *(podle nových maket)*. Jeden navigační panel se stromem a hledáním místo dvou, úzký horní řádek s cestou a přepínačem Stránka/Nástěnka. Na Stránce plynou poznámky pod sebou bez rámečků, barvu má jen lístek jako pruh vlevo. Formátovací lišta se ukáže u označeného textu a nesmí převzít fokus editoru. Na Nástěnce je dole lišta s vložením poznámky a mřížkou.
10. **Vkládání znakem `/`** *(podle nových maket)* na prázdném řádku: text, nadpis, odrážky, číslování, checklist, lístek. Totéž nabídne tlačítko plus. Jinde zůstane `/` obyčejným znakem a Esc nabídku zavře.

**Užitečné, součást rozsahu:** přichytávání k mřížce na nástěnce, zapínatelné.

**Volitelné, odloženo:** výběr více poznámek se zarovnáním a rovnoměrnými rozestupy, zoom, pravý inspektor, nový společný katalog ikon Design Kit. Zarovnání a rozestupy jsou v původním Definition of Done, jejich odložení je tedy skutečná změna plánu.

**Mimo rozsah:** média, přílohy, tabulky, kreslení, šablony, historie verzí, vazba na Calendar, změny Shellu.

### S4. Kam patří odložené nápady

Návrh zařazení. Zapsáno také v [ROADMAP](ROADMAP.md). Každá verze se dál schvaluje samostatně.

| Nápad | Kam | Proč |
|---|---|---|
| Výběr více poznámek, zarovnání a rovnoměrné rozestupy | 0.2.1 (pracovně) | Naváže na mřížku a historii změn z 0.2.0. Hromadná akce pak bude jeden krok Zpět. |
| Zoom nástěnky | 0.2.1 (pracovně) | Samostatná úprava zobrazení, uložené polohy se nemění. |
| Pravý inspektor | 0.3.0 | Smysl získá s obrázky a tabulkami, které mají více vlastností. |
| Společný katalog ikon Design Kit | 0.3.0, nebo Mastermind 0.9.0 | Podle toho, co přijde dřív. |

Plány 0.3.0 (média), 0.4.0 (znalosti) a 0.5.0 (Calendar) zůstávají beze změny obsahu, jen 0.3.0 přibere uvedené položky.

### S5. Data

- `schema: 2`. Stránka dostane `mode` (`board`/`page`, chybějící znamená `board`), poznámka typ `checklist` a `items[]` s `id`, `text`, `done`. U checklistu se `text` odvozuje z položek kvůli hledání.
- Stránka dostane volitelné `parentId`. Chybí-li, je tématem; jinak ukazuje na téma ve stejném bloku, které samo `parentId` nemá. Seznam `pages` zůstává plochý a jeho pořadí určuje pořadí témat i podstránek pod nimi, takže hledání, připnutí a slučování po blocích se nemění. Neplatný, cizí nebo hlubší odkaz validace odmítne. Stejné pole nese payload 2.
- ID položek jsou jedinečná jako ostatní ID. Návrh limitu: 500 položek na checklist, 1 000 znaků na položku.
- Čte se schéma 1 i 2. Pouhé otevření soubor nepřepíše; schéma 2 vznikne až prvním uložením změny.
- **Po prvním uložení už soubor neotevře k úpravám Memoir 0.1.1.** Před aktualizací proto udělat Backup V2. Automatická kopie starého souboru není součástí rozsahu.
- **Automatické zálohy:** uložený plán si pamatuje verzi payloadu každého modulu (`AutomaticBackups.CheckSelection`). Obsahuje-li Memoir, po přechodu na payload 2 se podle čtení kódu nespustí, dokud uživatel jednou nestiskne Uložit nastavení v Nastavení › Zálohování › Automatické zálohy. Ověřit na Windows a uvést při vydání.
- Payload 1 se při obnově převede na 2. Starší RadimNexus zálohu s payloadem 2 u Memoiru odmítne.

**Odchylky nového vzhledu od společných pravidel** *(podle nových maket)*: v postranním panelu nebude velký artwork podle [designového standardu](MODULE_DESIGN_GUIDELINES.md), zůstane na prázdném stavu a na kartě Domů. Ctrl+K hledá v Memoiru; až vznikne hledání napříč moduly (RH-017), zkratka přejde na něj.

### S6. Postup

Každý blok končí použitelnou aplikací.

| Blok | Obsah |
|---|---|
| A | Dvě makety (Stránka a Nástěnka, světlo/tma) ke schválení. Schéma 2, payload 2 a převod. |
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

- [ ] Hlavní scénář z bodu S1 projde v aplikaci včetně restartu, bez ztráty obsahu, polohy i pořadí.
- [ ] Soubor z 0.1.1 se otevře se všemi poznámkami, polohami a připnutím. Neúspěšný zápis zachová poslední platný soubor.
- [ ] Formátování mění jen zvolenou vlastnost a barvy přežijí změnu motivu.
- [ ] Undo/Redo vrátí každou operaci z bodu S3.4 jedním krokem a historie přežije přepnutí režimu i záložky.
- [ ] Checklist jde upravit v Memoiru i na Domů nad stejnými daty.
- [ ] Záloha 0.1.1 i nová záloha se obnoví nahrazením i sloučením.
- [ ] Téma s podstránkami přežije restart, přesun do jiného bloku i zálohu a obnovu.
- [ ] Vzhled odpovídá schváleným maketám.

### S9. Co bylo při plánování ověřeno

Přečten kód Memoiru, jeho testy a rozhraní záloh. Současný `main` se sestaví v Release bez varování. Testy Memoiru při plánování neproběhly a zjištění v bodě S2 vycházejí ze čtení kódu, ne ze spuštěné aplikace.

# Původní návrh MEM-EW

## 1. Výchozí stav a cíl

Memoir 0.1.1 je lokální editor bloků, stránek a volně rozmístitelných textových poznámek/lístků, s RTF, prostým textem pro hledání, automatickým ukládáním, Domů a Backup V2. `memoir.json` schema 1 (notebooks/pages/notes, stabilní GUID, logická geometrie 96 DPI, pinned) je jediný zdroj. `MemoirSession` sdílí modul a Domů, ukládá přes DocumentFile a společnou writer bránu. Zachovat tento princip a ověřit skutečný kód; nepřepsat celý editor. Náročnost orientačně 6/10.

## 2. MEM-EW-01 — Pracovní prostředí

- Profesionální desktopový editor: vlevo kompaktní navigace bloků a stránek, uprostřed dominantní pracovní plocha, kontextový inspektor jen pokud pomáhá; sbalitelné panely a pamatovaný layout, přístupné ovládání klávesnicí. Bez dekorativních údajů, bez redesignu Shellu.
- Jednotná galerie vlastních typů bloků, textová hierarchie a kompaktní příkazy (nový blok, stránka, vyhledat, vložit, formátovat, režim zobrazení). Předem připravit originální SVG referenční makety světlo/tma, běžné/minimální okno podle [Design Kitu](RADIMNEXUS_DESIGN_KIT.md); společné ikony použít z existujícího katalogu nebo vytvořit jen minimální skutečně potřebnou sadu v synchronizaci s Mastermind 0.9.0. Vlastní artwork Memoiru a limetkový akcent zachovat.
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
| A | audit Memoir 0.1.1, UI makety a skutečný model formátování; Design Kit první konzument podle pořadí etap |
| B | MEM-EW-01/02 — moderní editor a oba režimy |
| C | MEM-EW-03 — formátování, checklist, Undo/Redo |
| D | MEM-EW-04 — kompatibilita, Domů, Backup V2 a kvalitativní ověření |

Mimo rozsah: média/přílohy/tabulky/kreslení (0.3.0), znalostní funkce (0.4.0), Calendar (0.5.0), cloud, synchronizace a nový univerzální engine.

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

| Oblast | Stav |
|---|---|
| Plán MEM-EW | Připraven 25. 12. 2026 |
| Rozsah, testy a akceptace | Schváleno 25. 12. 2026 |
| Nové makety | Připraveny 26. 12. 2026, čekají na schválení |
| Implementace, migrace a testy | NOT STARTED |
| Kandidát, nezávislé review, vydání | NOT RUN |

**Další krok:** schválit nové makety, potom blok A podle bodu S6, tedy schéma 2 a payload 2. 
