# Memoir 0.5.0 — Knowledge Management (MEM-KM)

> **Přečíslováno 26. 12. 2026:** původně plán 0.4.0. Verzi 0.3.0 dostal chytřejší checklist, výběr více poznámek a zoom nástěnky ([ROADMAP](ROADMAP.md)). Obsah plánu se nemění.

**Projekt:** Boomhomer/RadimHub · RadimHub.Memoir  
**Stav:** implementace a ověření dokončeny 1. 1. 2027 na větvi `feature/memoir-knowledge-management` (verze `.csproj` zůstává `0.4.0` do schválení vydání).  
**Základ:** vydaný Memoir 0.4.0 (skutečná verze, SHA a kontrakty ověřit při zahájení).  
**Navržená větev:** `feature/memoir-knowledge-management`; pouze existující pracovní kořen.  
**Zdroje:** [RH-079](MEMOIR_RH079.md), [ROADMAP](ROADMAP.md), [Design Kit](RADIMNEXUS_DESIGN_KIT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílový rozsah 0.5.0 (MEM-KM): organizace znalostí, interní odkazy, historie, archiv/koš a výměna. Dokumentace není souhlasem se zahájením implementace, změnou obchodních priorit ani vydáním. Technický návrh, rozpočet, funkční akceptaci a případné volitelné položky potvrdit před zahájením.


## 1. Cíl

Memoir se stává lokální znalostní databází: poznámkové bloky obsahují témata a podstránky (úrovně zavádí už 0.2.0), stránky lze navzájem propojovat a hledat podle obsahu i metadat. Náročnost 6/10. Navázat na 0.2 až 0.4, nevytvářet nový editor ani databázový engine bez doložené potřeby.

## 2. MEM-KM-01 — Organizace, metadata a hledání

- Hierarchie blok, téma, podstránka je součástí [0.2.0](MEMOIR_0_2_0_PLAN.md) (rozhodnutí 26. 12. 2026). Tato etapa ji jen využívá, další úroveň ani sekce nepřidává. Kopie stránky má nová ID a přemapování vnitřních referencí.
- Štítky (vlastní názvy/barvy s Design Kitem), oblíbené, naposledy otevřené, řazení, filtr a přehled všech stránek. Štítek není fyzický soubor ani implicitní reminder. Viditelná navigace a breadcrumb, rychlý přechod.
- Hledání přes názvy, body, text RTF projekce, checklisty, tabulky, poznámky k médiím, štítky; výsledky s názvem a lokací, přímý přechod na stránku/blok. Odvozený index/cache navázaný na revizi a změny dat, ne druhý zdroj pravdy. Žádné OCR, čtení příloh nebo prohledávání libovolného disku. Omezit počet zobrazených výsledků s informací a možností upřesnění.

## 3. MEM-KM-02 — Interní odkazy a šablony

- Vložit odkaz na stránku nebo blok poznámky výběrem z katalogu, reprezentace stabilním ID (ne názvem nebo lokální cestou). Kliknutí aktivuje správnou stránku a přejde na blok, historii navigace aktualizuje. Přejmenování/přesun nezneplatní odkaz; smazaný či nepřístupný cíl označit a nabídnout bezpečný výběr náhrady. Nikdy tiše nepřesměrovat na stejně pojmenovanou stránku.
- Zpětné odkazy odvozené z existujících referencí, žádná dvojí údržba referenčního katalogu. Zobrazit seznam odkazujících stránek a konkrétní kontext; žádná povinná grafová vizualizace v tomto vydání.
- Galerie továrních šablon: Projektové poznámky, Schůzka, Návod, Studijní poznámka, Výzkum, Checklist, Brainstorm, Denní zápis (pracovní katalog osmi). Později vlastní šablona z aktuální stránky s výběrem zachovaných dat, výchozí vynechání citlivého textu/příloh dle explicitní volby. Nová stránka vlastní ID; neplatné vazby odstranit s diagnostikou, původní šablonu neměnit. Reference a média buď skutečně vložené, nebo jasně odkazy. Náhled generovat z rendereru bez ostrých privátních dat.

## 4. MEM-KM-03 — Historie, archiv a koš

- Historie verzí stránky jako přiměřená lokální ochrana před omylem, nikoliv duplicita Undo nebo cloudový audit. V A stanovit spouštěče snapshotu, limit velikosti/počtu, dobu uchování a možnost ručního vytvoření/odstranění; žádné nekonečné uchovávání každého stisku klávesy. Obnova z historie otevře náhled a po potvrzení vytvoří novou verzi, nikoliv přepíše slepě originál. Chránit připnutí, reference a sdílené prostředky potřebné historií.
- Archiv je vratný stav podstránky nebo tématu včetně jeho podstránek, mimo běžný aktivní seznam; koš je obnovitelný stav s původním členstvím, ID a daty. Otevření z koše jen zřetelně označené; trvalé odstranění pouze explicitně z koše po potvrzení. Nemazat automaticky, externí originály nikdy.
- Při obnově z koše řešit konflikt původního tématu a názvu, nabídnout bezpečné umístění; odkazy zachovat. Hledání implicitně active, explicitně i archiv/koš. Připnuté poznámky z archivu/koše nemají být na Domů aktivní; pravidlo návratu připnutí popsat a ověřit.
- Koš/archiv a potřebné uložené verze zahrnout do modulového Backup V2; doklad kapacity a ochrany binárních referencí. Pokud by úplná historie porušila skutečné limity, rozhodnout předem o retenci a zálohovací politice, nic tiše nevynechat. Fyzicky uvolnit prostředky jen po prokazatelném ukončení všech odkazů včetně historie.

## 5. MEM-KM-04 — Import a export

- Markdown import/export dokumentované bezpečné podmnožiny (nadpisy, odstavce, seznamy, checklisty, jednoduché tabulky/odkazy). Případná aktiva jako jasně řízený balík jen při schváleném kontraktu; žádný automatický přístup k libovolné cestě, HTML, skriptům ani síti. Import vytvoří novou stránku s náhledem a mapováním. Oznámit nepodporované prvky a co se nepřenese, nevracet zdrojový RTF jako Markdown bez konverze.
- PDF export aktuální stránky (stránkový režim; u nástěnky jasná volba fit či dokumentovaná paginace), skutečný čitelný výstup s obrázky, tabulkami, callouty a textem. Reuse existující ověřené technologie, ne screenshot celé aplikace; žádný PDF import/OCR v této etapě. Náhled, ochrana proti přepsání existujícího cíle, temp a bezpečná publikace. Export nemění zdroj/dirty stav.
- Dokumentovat věrnost jednotlivých formátů: nativní data a Backup V2 jsou autoritativní, Markdown je obsahová výměna, PDF vizuální výstup. Nevytvářet nový nativní formát jen kvůli exportu.

## 6. MEM-KM-05 — Integrace a ověření

- V A audit schématu a media storage z 0.3, vhodné verze nových polí, ID a recovery/merge. Ošetřit chybějící cíle, konflikty ID i downgrade; zachovat původní soubor při migraci. Domů, pinned, Undo a session se neobcházejí.
- Dataset: 3 bloky, 5 témat s podstránkami, celkem 20 stránek, 8 propojených stránek, 2 odkazy na později odstraněný cíl, 1 archiv, 1 koš, 3 verze stránky s obrázkem, 2 šablony. Jedna stránka s 30 smíšenými bloky, český Markdown round-trip v podporovaném rozsahu, PDF vizuální kontrola. Ověřit skutečnou zálohu a obnovu, včetně vazeb, historie/koše a médií, i starší archiv bez nových metadat.
- Kontrola rychlosti hledání a navigace na stejné fixture; vizuál seznamu, štítků, odkazů, historie a exportu. Cílený test přejmenování/přesunu, kolekce a permanentního smazání pouze na izolovaných datech.

| Checkpoint | Obsah |
|---|---|
| A | audit 0.3, návrh navigace a kontrakt ID/historie |
| B | MEM-KM-01/02 — organizace, hledání, odkazy, šablony |
| C | MEM-KM-03/04 — historie, archiv, koš, Markdown/PDF |
| D | MEM-KM-05 — kompatibilita, Backup V2 a kandidát |

Mimo rozsah: Calendar (0.5), globální knowledge graph s automatickou analýzou, internetové synchronizace, kolaborace, OCR, PDF import, plánovač.

## Definition of Done

- [x] Organizace, vyhledání a navigace interními/zpětnými odkazy fungují v reálném editoru.
- [x] Šablony, historie a koš/archiv zachovávají identitu, metadata, média a bezpečnou obnovitelnost.
- [x] Dokumentovaný Markdown import/export a PDF výstup odpovídají deklarované věrnosti.
- [x] Backup V2 round-trip (payload 4 + zpětná kompatibilita 1–3), regrese `--memoir-050` (3/3) a `--memoir` (89/91; 2 testy `WindowFromPoint` zakryté jiným oknem plochy), vizuální kontrola snímků ve tmavém i světlém motivu.
- [ ] Sloučení do `main`, navýšení verze na `0.5.0`, aktualizace `CHANGELOG`/`MODULE_VERSIONING`/`ROADMAP`/`INDEX` a vydání (čeká na souhlas Radima).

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
| Plán MEM-KM | Připraven 25. 12. 2026, schválen k realizaci 1. 1. 2027 |
| Implementace, schéma 4, Backup V2 payload 4, Markdown/PDF a testy | DONE (`feature/memoir-knowledge-management`, Release 0 varování, `--memoir-050` 3/3 PASS, `--memoir` 89/91 PASS, vizuálně zkontrolováno) |
| Sloučení do `main`, bump `0.5.0` a vydání | Čeká na schválení Radima |

**Další krok:** schválit sloučení do `main` a vydání Memoir `0.5.0`, nebo vyžádat úpravy před vydáním.
