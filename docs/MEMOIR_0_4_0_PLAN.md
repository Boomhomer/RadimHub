# Memoir 0.4.0 — Rich Content & Media (MEM-RC)

> **Přečíslováno 26. 12. 2026:** původně plán 0.3.0. Verzi 0.3.0 dostal chytřejší checklist, výběr více poznámek a zoom nástěnky ([ROADMAP](ROADMAP.md)). Obsah plánu se nemění.

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** produktový směr a implementační návrh připraveny 25. 12. 2026; implementace nezahájena.  
**Základ:** vydaný Memoir 0.3.0 (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-rich-content`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.4.0 (MEM-RC): obrázky, přílohy, tabulky, odkazy, informační bloky a jednoduché skici. Dokumentace není souhlasem se zahájením implementace, změnou obchodních priorit ani vydáním. Technický návrh, rozpočet, funkční akceptaci a případné volitelné položky potvrdit před zahájením.


## 1. Záměr

Rozšířit textové stránky a nástěnky o skutečně editovatelný multimediální obsah. Náročnost 7/10. Zachovat stabilní ID, jeden MemoirSession, oba režimy, Undo/Redo, Domů, offline provoz a Backup V2. Nezaměnit zobrazení souboru za jeho bezpečné spravované uložení.

## 2. MEM-RC-01 — Obrázky a vektorová grafika

- Drag & drop z Průzkumníku, vložení ze schránky a výběr souboru. Podporované formáty vyjmenovat po auditu dekodérů (min. PNG/JPEG, statické SVG v bezpečné podmnožině). Vždy náhled, potvrzení a možnost zrušit bez změny. Evidovat originální bajty spravované kopie a odvozenou miniaturu odděleně; miniatura není originál.
- Blok obrázku: popis, změna velikosti s uzamčeným poměrem stran, fit, zvětšený náhled, kopie/přesun; volitelná ruční rotace pouze pokud je ve schváleném rozsahu. Na nástěnce polohovat, na stránce v pořadí. Neplnit RTF surovými megabajty ani nevytvářet druhý renderer pro náhled bez potřeby.
- [RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md): společné palety; ikony pro informační bloky, nástroje a označení dodá [společný katalog ikon](ICON_CATALOG_PLAN.md), který musí být hotový dřív (bloky IK-A a IK-B). Vlastní SVG je uživatelský zdroj Memoiru; použít ověřenou statickou subset a případnou sdílenou validaci z Mastermind 0.9.0, pokud již existuje a skutečně vyhovuje. Bez skriptů, externích entit/zdrojů, URL načítání, aktivního HTML a neomezeného XML. Pokud vektorový backend není připraven, rozhodnout před implementací o bezpečném omezení, ne prohlásit rastrový převod za vektorový.
- Limity před alokací/dekódováním: vstupní velikost, rozměry, pixel count, počet prostředků a součet velikostí; konkrétní hranice vycházejí ze stávajících kontraktů a malého prototypu. Zobrazit jasnou chybu, ne tiše zmenšit originál.

## 3. MEM-RC-02 — Přílohy a odkazy

- Vložená spravovaná kopie souboru (název, typ, velikost, SHA-256, popis), samostatná akce Uložit kopii / Otevřít po souhlasu uživatele. U externí reference jasně označit, že původní soubor může zmizet a jeho bajty nejsou v záloze. Externí soubory automaticky nepřesouvat, nemaž, nespouštěj; cesta ani obsah nejsou příkaz.
- Deduplikace podle plného SHA-256 pouze v úložišti Memoiru. Změna názvu nemění identitu obsahu; mazání bloku nesmí zničit jinou referenci nebo připnutý/obnovený objekt. Správa orphanů nedestruktivně a až po prokázání nepoužívání.
- Webový odkaz jako bezpečný uživatelský text a explicitní otevření HTTP(S); žádné automatické stahování náhledů, autentizovaných stránek či vzdálených prostředků. Kopírování/duplikace musí zachovat odkazy a spravované přílohy, případně správně přemapovat ID.
- Domů: kompaktní miniatura nebo reprezentace přílohy a bezpečný přechod na stránku. Nevykreslovat celý dokument v kartě a nezaměňovat sticky note s druhou datovou kopií.

## 4. MEM-RC-03 — Tabulky, callouty a skica

- Jednoduchá editovatelná tabulka: přidat/odebrat řádek/sloupec, měnit text buněk, šířky a zarovnání; výběr, kopírování a vložení prostého tabulkového textu. Bez vzorců, slučování komplexních rozsahů, přepočtů a Excel enginu. Model řádků/buněk s bezpečnými limity, hledání v textu.
- Barevné informační bloky (informace, tip, pozor, citace, rozhodnutí) jako formátovaný editovatelný blok s volitelnou sdílenou ikonou; rozpoznatelný i bez barvy. Galerie presetů, bez nadbytečných nových typů.
- Jednoduché skicovací plátno uvnitř bloku: pero, zvýrazňovač, guma, barva, tloušťka, Undo/Redo, uložení v bezpečně validovaném modelu tahů. Přesná reprezentace a minimální nástrojová sada po prototypu; žádné OCR, tlaková kalibrace tabletu, CAD ani kompletní malovací aplikace.
- Všechny nové bloky podporují běžné přesuny, kopie, pořadí a zachování obsahu v obou režimech. Hledání minimálně v popiscích, textu buněk a calloutů; neprohledávat binární přílohy.

## 5. MEM-RC-04 — Datový kontrakt a Backup V2

- V A ověřit skutečné limity MemoirTransfer, DocumentFile, Backup V2 payloadu a diskové obnovy; nerozšiřovat JSON o neomezený base64 obsah. Zvolit modulové spravované úložiště nebo kompaktní kontejner pouze podle doložené potřeby a limitů. Pokud více souborů, řešit kvóty, úplnost, revizi katalogu a binárních dat a obnovu v jedné transakci; nedopustit opakování problémů Mastermind 0.6.1 (sirotci, konfliktní migrace, kvóty, neúplné zálohy).
- Stav poznámek a reference musí být atomicky konzistentní i při výpadku. Provenance/SHA a bezpečné importy; původní soubory nesmí být odstraněny při neúspěšné migraci. Limity stanovit s reálným vzorkem, neměnit globální bezpečnostní limity ani sdílené komponenty bez zvláštního souhlasu.
- Skutečný publish + restore nového formátu, starší záloha 0.1/0.2 dle kontraktu, odmítnutí chybějícího/poškozeného prostředku ještě před obnovou, případný Merge se stabilními ID a bez osiřelých vazeb. Zachovat příslušnou politiku KeepLocal/UseIncoming nebo předem schválit bezpečnou alternativu, pokud ji nový model vyžaduje.
- Dataset: 3 bloky, 8 stránek, 6 běžných obrázků (včetně bezpečného SVG), 3 malé přílohy, 2 tabulky, callouty/skica, jedna duplicitní příloha, jeden neplatný SVG a jeden vadný chybějící prostředek. Při selhání původní data nedotčená. Ověřit save/load, Undo, schránku, Domů a odezvu s 20 smíšenými bloky.

| Checkpoint | Obsah |
|---|---|
| A | audit 0.2, prototyp media storage, SVG/renderer, návrhy bloků |
| B | MEM-RC-01/02 — obrázky, přílohy, odkazy a spravovaný životní cyklus |
| C | MEM-RC-03 — tabulka, callout, skica |
| D | MEM-RC-04 — formát, migrace, Backup V2, UI a kandidát |

Mimo rozsah: OCR, rozpoznávání rukopisu, přehrávač médií, univerzální SVG editor, Excel/PDF editor, cloud, OCR příloh, znalostní funkce 0.5.0.

## Definition of Done

- [ ] Bezpečně vložené spravované obrázky/SVG/přílohy, externí odkazy jasně odlišené.
- [ ] Tabulky, informační bloky a skici reálně použitelné v obou režimech.
- [ ] Všechny binární reference úplné i po kopírování, restartu a Backup V2; staré zálohy čitelné, poškozené odmítnuty.
- [ ] Vizuální ověření, cílená regrese a izolovaný kandidát.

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
| Plán MEM-RC | Připraven 25. 12. 2026 |
| Implementace, migrace a testy | NOT STARTED |
| Kandidát, nezávislé review, vydání | NOT RUN |

**Další krok:** potvrdit konkrétní technický rozsah a testovací rozpočet před zahájením. 
