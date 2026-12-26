# Memoir 0.6.0 — Calendar Integration (MEM-CI)

> **Přečíslováno 26. 12. 2026:** původně plán 0.5.0. Verzi 0.3.0 dostal chytřejší checklist, výběr více poznámek a zoom nástěnky ([ROADMAP](ROADMAP.md)). Obsah plánu se nemění.

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** produktový směr a implementační návrh připraveny 25. 12. 2026; implementace nezahájena.  
**Základ:** vydaný Memoir 0.5.0 a skutečně aktuální Calendar (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-calendar-integration`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.6.0 (MEM-CI): propojení poznámek s událostmi a osobní deník. Dokumentace není souhlasem se zahájením implementace, změnou obchodních priorit ani vydáním. Technický návrh, rozpočet, funkční akceptaci a případné volitelné položky potvrdit před zahájením.


## 1. Cíl a hranice

Navázat na historický návrh RH-079 [Calendar Integration](ROADMAP.md). Náročnost původní vize 5/10, upřesnit podle aktuálního Calendaru a kontraktů Shellu. Radim plánuje den v Calendaru a pracovní poznámky, zápisy ze schůzek a deník vede v Memoiru. Dvě samostatné aplikace se společným navigačním rozhraním, ne jedna databáze nebo duplikace textu. Calendar zůstává autoritativní pro kalendářové záznamy, Memoir pro stránky/poznámky.

## 2. MEM-CI-01 — Obousměrná vazba

- Z Memoiru vybrat existující událost (datum, rozumný rozsah a rychlé hledání), připojit referenci na stabilní ID události a případně výskyt opakované události, pokud aktuální Calendar takovou stabilní identitu podporuje. Z Calendaru vytvořit/otevřít/připojit poznámku na její skutečné ID. Změna názvu, data nebo přesun poznámky nemění vazbu; nespoléhat na shodu textu/datumu.
- Vazbu držet v jediném autoritativním modelu, pro druhou stranu odvozený seznam. V A vybrat vhodného vlastníka a minimální typovaný navigační kontrakt přes Shell, bez přímé výrobní závislosti jednoho modulu na UI druhého. Umožnit více poznámek k události a více událostí k poznámce pouze pokud to konkrétní workflow a model potřebují (přesné kardinality potvrdit).
- Při smazání/archivování, zrušení, přesunu nebo chybějící události nabídnout srozumitelný stav a možnost odpojit/nově připojit. Žádné kaskádové mazání cizích dat. Vytvoření nové poznámky z události je explicitní akce, nejprve potvrdit její umístění nebo využít uloženou uživatelskou předvolbu; opakovaný stisk nesmí vytvářet nechtěné duplicity. Chyba vytvoření ponechá původní událost.
- Navigace přepíná existující panel/záložku, zachovává dirty stav a živé relace; neotvírat druhou instanci. Pokud druhý modul není dostupný, poznámky a kalendářové záznamy stále samostatně použitelné.

## 3. MEM-CI-02 — Denní a týdenní deník

- Rychlý příkaz „Dnešní zápis“, volba dne nebo ISO týdne a přechod mezi dny/týdny, kompaktní přehled. Jeden uživatelem vytvořený denní/týdenní zápis per zvolený deník a datum/týden; duplicitní otevření aktivuje existující stránku. Neprodukovat prázdné stránky automaticky pro každý den.
- Uživatel zvolí blok/sekci deníku a šablonu; denní zápis obsahuje místo pro poznámky, plán a reflexi, týdenní přehled cíle, dokončené a další kroky. Využít šablony, checklisty a metadata 0.4, nikoli nový typ neslučitelný se stávajícím editorem.
- Volitelný kontext událostí dne/týdne číst z Calendaru, jasně odlišit živý přehled od ručně vloženého textového snapshotu. U živého přehledu změna v Calendaru se projeví bez přepisu poznámek. Datum/čas podle uživatelského lokálního kontextu, ISO týden a přelom roku; celodenní události a poznámky Calendaru podle skutečných datových typů.
- Šablona poznámky ze schůzky (téma, poznámky, rozhodnutí, kroky, checklist) může vzniknout z konkrétní události; předvyplnění názvu/data explicitně. Nepřepisovat později uživatelem editovaný text automatickou aktualizací události.

## 4. MEM-CI-03 — Domů a přehled

- Na Domů zachovat stávající MemoirHomeBoard a Calendar InfoCenter. Přidat jednoduchý kontextový odkaz na dnešní zápis a dostupné propojené poznámky jen v odsouhlaseném rozsahu; žádná další plná nástěnka, duplicita poznámek a hodin nebo redesign všech layoutů. Zpřístupnit přehled připnutých poznámek a checklist položek z reálného Memoiru bez duplikace ukládání.
- Použít společné ikony poznámky, dne, odkazu, checklistu z [Design Kitu](RADIMNEXUS_DESIGN_KIT.md); vlastní barvy a značky modulů zachovat. UI se chová i s vypnutou nástěnkou, prázdným dnem a nepřístupným modulem. Nezavádět notifikační službu, plánování a připomínky checklistu ani automatické úkoly Calendaru.
- Slučovat pouze dotčená sdílená rozhraní; změny Shellu/Core/Calendaru a verzí jen při konkrétní potřebě a odsouhlaseném integračním rozsahu.

## 5. MEM-CI-04 — Backup V2 a vazby při obnově

- Identitu vazby uložit přenositelně, ne jako datovou kopii druhého modulu nebo absolutní cestu. Vyřešit explicitní stav při selektivní obnově jen Memoiru, jen Calendaru a obou: chybějící cíl zůstává jako reference s diagnostikou, nikdy nevytvářet fiktivní událost ani tiše nespárovat stejný název. Obnovu společné vazby nelze bezmyšlenkovitě zálohovat dvakrát; autoritativní vlastník a preview zdůvodnit v A.
- Při operaci CreateAndLink konzistentní výsledek nebo bezpečné nedestruktivní zotavení, pokud zápis druhého modulu selže; nepředstírat distribuovanou transakci, pokud ji infrastruktura neumí. Zachovat freeze, restore a revision ochrany obou modulů. Přístup k ostrým datům nepraktikovat během testů.
- Dataset: 3 denní zápisy, 2 týdny včetně přelomu roku, 5 událostí (včetně celodenní, přesunuté, odstraněné a opakované podle dostupnosti), 3 linked poznámky, 2 bez vazby, 1 archiv nebo koš. Ověřit otevření z obou směrů, přejmenování, odpojení, CreateAndLink při selhání, odkazy po restore. Skutečný Backup V2 round-trip obou komponent a samostatná selektivní obnova každé.

| Checkpoint | Obsah |
|---|---|
| A | audit skutečného Memoir 0.4, Calendar, Shell; kontrakt identit a odvozování backlinků, UI |
| B | MEM-CI-01 — odkazy a navigace |
| C | MEM-CI-02/03 — deník, schůzka, přehled Domů |
| D | MEM-CI-04 — kompatibilita, backup/restore, dotčené regrese a kandidát |

Mimo rozsah: cloud, externí kalendáře, synchronizace účtů, plánovač úkolů, automatické generování denních zápisů, duplicitní notifikace, sdílená databáze a redesign Shellu.

## Definition of Done

- [ ] Odkazy fungují obousměrně se stabilní identitou, bez mazání druhého modulu.
- [ ] Denní/týdenní deník a poznámka ze schůzky skutečně fungují; žádná automatická duplicita.
- [ ] Domů i oba moduly fungují samostatně, při chybě či chybějícím partnerovi.
- [ ] Skutečné selektivní i kombinované zálohy, relevantní regrese obou modulů a kandidát.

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
| Plán MEM-CI | Připraven 25. 12. 2026 |
| Implementace, migrace a testy | NOT STARTED |
| Kandidát, nezávislé review, vydání | NOT RUN |

**Další krok:** potvrdit konkrétní technický rozsah a testovací rozpočet před zahájením. 
