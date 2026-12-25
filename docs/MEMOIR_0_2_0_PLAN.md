# Memoir 0.2.0 — Editor & Workspace (MEM-EW)

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** produktový směr a implementační návrh připraveny 25. 12. 2026; implementace nezahájena.  
**Základ:** vydaný Memoir 0.1.1 (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-editor-workspace`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.2.0 (MEM-EW): moderní pracovní prostředí a profesionální psaní. Dokumentace není souhlasem se zahájením implementace, změnou obchodních priorit ani vydáním. Technický návrh, rozpočet, funkční akceptaci a případné volitelné položky potvrdit před zahájením.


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
- [ ] Formátování, checklisty, přesuny, zarovnání a Undo/Redo fungují bez změny nesouvisejících vlastností.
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
| Implementace, migrace a testy | NOT STARTED |
| Kandidát, nezávislé review, vydání | NOT RUN |

**Další krok:** potvrdit konkrétní technický rozsah a testovací rozpočet před zahájením. 
