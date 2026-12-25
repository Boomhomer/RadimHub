# Mastermind 0.6.0 — Graphics & Styles (MM-GS)

**Projekt:** Boomhomer/RadimHub · RadimHub.Mastermind  
**Stav:** schváleno k implementaci a přímému vydání po kvalifikaci (25. 12. 2026); rozhodnutí z technického review zapracována níže.  
**Základ:** vydaný Mastermind 0.5.0 na `main` (`d193d32`).  
**Větev:** `feature/mastermind-graphics-styles`.  
**Zdroj:** [ROADMAP.md – Mastermind](ROADMAP.md#mastermind--produktový-plán-po-rh-081-schváleno-17-12-2026), [RH-065](MASTERMIND_RH065.md), [MM-NC 0.5.0](MASTERMIND_NODE_CONTENT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

### Schválená technická rozhodnutí (25. 12. 2026)

- **Schéma `.mmind` v6:** Zavedeno aditivně (`CurrentVersion = 6`); v1–v5 se čtou beze změny a odmítají v6 pole/položky (`icons/{sha256}`).
- **Tovární ikony (48 ks):** Čisté vektorové `SKPath` přímo v kódu (6 kategorií × 8 ikon: Stav, Priority, Myšlenky, Plánování, Technologie, Organizace); původních 6 hodnot enumu `Symbol` zachováno beze změny.
- **Vlastní ikony:** Pouze validovaný **PNG** (max 256 KiB, max 512×512 px, deduplikace přes `icons/{sha256}` v `.mmind`). SVG explicitně odloženo (bez nové externí knihovny).
- **Tovární knihovna:** 8 motivů (stávající 3 + 5 nových), 6 palet větví, 8 presetů uzlů + 3 presety vztahů, 8 továrních šablon.
- **Výměna stylů:** Verzovaný UTF-8 JSON balíček (`.mmstyle.json`) s přísnou validací a náhledem konfliktů.
- **Dědění stylů:** Aditivní `StyleOverride` (nullable vlastnosti) + jednotný `StyleResolver` sdílený mezi geometrií, vykreslováním a exportem; staré v1–v5 mapy zachovávají svůj explicitní vzhled.
- **Backup V2:** Rozšíření pouze modulového adaptéru `MastermindTransfer` o knihovní prostředky/šablony v `managed/maps` bez zásahu do sdíleného Backup/Restore enginu a bez snížení kvóty 63 map.
- **Plovoucí paleta:** Nefokusovatelný overlay/control (`Selectable = false`), který nekrade klávesový fokus plátnu.
- **Vydání:** Po dokončení a kvalifikaci vydat rovnou do `main` + `artifacts/current` a uklidit dočasné větve/složky.

## 1. Uživatelský scénář a cíl

Radim vytvoří mapu, vybere sadu ikon, paletu a styl témat, zvýrazní rozhodnutí nebo rizika, použije vlastní preset na větev a uloží hotovou mapu jako šablonu. Profesionální vzhled má vzniknout několika úkony bez ruční editace každého uzlu. Existující editace, struktury, Undo/Redo, export i přenositelnost zůstanou funkční.

**Nutné:** grafická knihovna a import vlastních ikon, oblíbené, palety a presety, dědění a výměna stylů, rozšířená galerie šablon, plovoucí paleta.  
**Užitečné (k rozhodnutí v rámci rozsahu):** konkrétní počet továrních zdrojů, formát výměny stylů, výběrové nastavení šablon a případné doplňkové formáty ikon.  
**Mimo rozsah:** nové diagramové struktury, nový artwork modulu, cloud/marketplace, animace, import XLSX/CSV/.xmind, více dokumentů, redesign Shellu.

## 2. Výchozí technické řešení

V dostupném kódu 0.5.0:
- [Map.cs](../src/Modules/Mastermind/Map.cs) má konkrétní `Style` na uzlu, `Symbol Icon`, výběr, `History`, sedm struktur a kombinované větve. Dosavadní styl obsahuje výplň, obrys, písmo, tvar, spojnice atd.
- [Library.cs](../src/Modules/Mastermind/Library.cs) ukládá `LibraryEntry` a `NamedTheme[]` jako JSON s limitem 4 MiB. [MapTemplates.cs](../src/Modules/Mastermind/MapTemplates.cs) obsahuje základní tovární šablony. [Workspace.Toolbar.cs](../src/Modules/Mastermind/Workspace.Toolbar.cs), `Galleries.cs` a inspektor již mají ovládání motivů.
- [MapFile.cs](../src/Modules/Mastermind/MapFile.cs) používá ZIP v5 s `map.json`, `images/{guid}`, `attachments/{sha256}`; celkový limit 16 MiB včetně rozbaleného obsahu, přísná validace názvů/položek a odmítnutí vyšších verzí. Nepřidávat nový typ aktiva bez zahrnutí všech cest (save/recovery/clipboard/export/restore).
- [Renderer.cs](../src/Modules/Mastermind/Renderer.cs) a Geometry sdílí vykreslování na plátně a při PNG/PDF exportu. [MastermindTransfer.cs](../src/Modules/Mastermind/MastermindTransfer.cs) je modulový adaptér Backup V2 pro `managed/maps` a knihovnu.

Před implementací ověřit aktuální stav všech dotčených cest. Rozšířit existující doménové a UI vrstvy, nikoli vytvářet nové obecné grafické enginy.

## 3. MM-GS-01 — Ikony a knihovna grafických značek

- Tovární konzistentní vektorové ikony s českými názvy a kategoriemi (stav, priority, myšlenky, plánování, technologie, organizace). Nepoužívat emoji jako náhradu grafické knihovny, zachovat dosavadní symboly a jejich hodnoty enumu.
- Navržený start 40–60 pečlivě vybraných ikon, počet potvrdit před zahájením. Vyřešit licenci a přiložit atribuci; bez licencí nepřebírat chráněné vizuály. Tovární položky neměnné.
- Galerie se skutečnými náhledy, kategoriemi, rychlým hledáním, oblíbenými a akcí odebrat ikonu; zvolená ikona je rozpoznatelná v inspektoru.
- Import vlastních PNG jako nejjednodušší bezpečný formát; SVG pouze po schválení omezeného bezpečného parseru nebo převodu bez skriptů, external refs, CSS/URL či aktivního obsahu. Limit velikosti/rozměrů odvodit z existujících obrazových limitů a rozpočtu souboru; validovat před dekódováním. Uložit přenositelný obsah, nikoliv původní absolutní cestu. Vyřešit duplicitu jména/obsahu, poškozené soubory a chybějící prostředek.
- Použití vesměs jednoho uzlu i výběru více uzlů; jedna vratná operace, zachovat priority, značky, obrázky, přílohy a zbytek obsahu.
- Při odstranění vlastní ikony z knihovny existující mapa zůstane beze změny. Novou grafickou referenci vložit do mapy jen tehdy, je-li platný i obsah. Duplikování, kopírování mezi mapami, recovery, Cleanup a Backup V2 zahrnou všechny referencované prostředky.
- Stejná ikona a velikost na plátně i v PNG/PDF, včetně všech tří režimů zobrazení uzlů a přístupného popisku.

**Akceptace:** vlastní ikona použitá v mapě je dostupná na jiném profilu bez původní knihovny; import odmítne neplatný obsah a nerozbije dokument nebo oblíbené položky.

## 4. MM-GS-02 — Motivy, palety a presety

| Prostředek | Význam |
|---|---|
| Motiv | Ucelený vzhled mapy (nezávisle na tématu aplikace) |
| Paleta | Barvy a pravidla obarvování větví |
| Preset | Podmnožina podporovaných grafických vlastností konkrétního typu |
| Šablona | Výchozí struktura a obsah nové mapy, případně motiv a presety |

- Rozšířit existující galerii, nezahlcovat hlavní toolbar. Náhledy generovat skutečným rendererem; regenerovatelné cache mimo Backup V2. Zachovat stávající tovární/vlastní motivy.
- Navržený výběr knihovny: 6–10 vizuálně odlišných motivů a přiměřený počet palet/presetů, s předností užitečných profesionálních variant. Referenční rodiny v RH-065 §4.3; nepřidávat neexistující efekty rendereru. Konkrétní rozsah potvrdit v A.
- Palety použitelné na celé mapě, s automatickým barvením hlavních větví pouze dle zvoleného pravidla. Presety pro uzly (např. Riziko, Rozhodnutí, Milník) a již podporované vztahy/grafické objekty; nepřidávat procesní sémantiku.
- Vlastní motiv/paletu/preset lze odvodit z výběru či existující definice, pojmenovat, uložit, nalézt a odstranit; u továrních položek pouze vytvořit kopii. Při změně v knihovně se dříve uložené mapy samovolně nemění.
- Přenos stylů mezi mapami: kopírovat jen zvolený styl. Pro výměnu vlastních motivů/palet/presetů navržen malý verzovaný UTF-8 JSON balíček (přesný kontrakt až v A) s validací známých vlastností, mezí a identity. Žádné spustitelné instrukce, vlastní fonty či automatické síťové zdroje. Konflikt názvů řešit náhledem a potvrzením; nic tiše nepřepisovat. Pokud souborový balíček v návrhu nebude schválen, ponechat tuto část jako backlog, nikoli skrytou podmínku.
- Ošetřit chybějící font bezpečným fallbackem a viditelným stavem; nešířit fontové soubory bez licence.

**Akceptace:** změna palety či presetu nezasáhne obsah, ID, pozice ani relace; lokální i tovární preset se chová rovnocenně v editoru a exportu; uživatelská knihovna přežije restart a selektivní obnovu.

## 5. MM-GS-03 — Dědění stylů a hromadná editace

- Výchozí precedence: motiv mapy → pravidlo úrovně → zděděné pravidlo větve (nejbližší předek má přednost) → explicitní vlastnost uzlu. Počítat po jednotlivých vlastnostech, nikoli kopírovat celý styl při každé změně. V A potvrdit, které vlastnosti mají smysl dědit (grafické parametry uzlu/větve; nesouvisející obsah nikdy).
- U staré mapy v1–v5 neoznačit historicky uložený konkrétní styl bez důkazu jako implicitní: zachovat vzhled a porovnání exportu. Obnovit dědění až z explicitního příkazu. Preferovat aditivní datový model s lokálními override; nerozhodovat o migraci podle pouhé shody barvy s motivem.
- Při přesunu do jiné větve se děděné hodnoty přepočtou podle nové hierarchie, explicitní zůstanou. Kombinované layouty, všech sedm struktur, složené větve a volná struktura nad stejným resolverem. Invalidaci geometrie provést pouze podle skutečné potřeby; žádné výpočty dědění v každém samostatném rendereru.
- Nabídnout rozsah: mapa, úroveň, větev, uzel, více vybraných uzlů; funkce „Obnovit děděný styl“ (zvolené vlastnosti nebo celý styl) a „Kopírovat formátování“. Smíšené hodnoty explicitně indikovat; aplikovat pouze změněné vlastnosti. Přepsání lokálních override je viditelné a potvrzené, ne implicitní.
- Undo/Redo zahrnuje celý uživatelský příkaz, nikoliv jednu položku za druhou. Změny obnoví i původní efektivní styly a geometrii; prázdný/no-op příkaz nevytváří záznam historie.
- Hotové mapy obsahují všechny definice potřebné k samostatnému renderování; knihovní ID může být informací pro UI, ne podmínkou renderování.

**Akceptace:** na tříúrovňové mapě s lokální výjimkou změnit motiv, styl úrovně a větev, přemístit uzel, zrušit override a provést Undo/Redo. Správný vzhled po uložení/načtení, exportu i kopírování na druhý profil.

## 6. MM-GS-04 — Šablony a rychlé formátování

- Galerie továrních šablon v existující knihovně: příklady brainstorming, porada, projekt/roadmapa, rozhodování, studium, organizace, Ishikawa. Navržených 8–12 praktických šablon v několika kategoriích před zahájením potvrdit; žádné nepodporované „procesní aplikace“.
- Uložit vlastní mapu jako šablonu s výběrem zachovaných listů, struktury, textu, motivu/stylů, poznámek a potřebných obrázků/příloh. Výchozí bezpečná volba nezahrnuje citlivé poznámky a přílohy bez aktivního souhlasu. Pokud je příloha či list vynechán, přemapovat nebo transparentně odstranit neplatné interní reference.
- Ze šablony vzniká samostatná mapa s novými identitami a správně přemapovanými interními odkazy, nikoli další zapisovatel téže mapy. Při vytváření šablon a map využít existující doménovou kopii. Tovární šablony neměnit; uživatelské lze spravovat.
- Plovoucí kontextová paleta v editoru při vhodném výběru: pouze nejčastější akce (výplň, barva textu, tvar, tučné, preset). Přesnou sadu potvrdit UX návrhem; důležité podrobnosti zůstávají v inspektoru. Sdílet stejné command/Apply služby, Undo/Redo a validační pravidla.
- Paleta nesmí překrývat editovaný text, minimapu ani zasahovat mimo plátno; přizpůsobí se malému oknu, zmizí při inline editaci, tažení, ESC či změně výběru a nekrade klávesový fokus. Zachovat kontextová menu i klávesnice; žádná dvojí synchronizace stavu.

**Akceptace:** z uložené vlastní šablony vzniknou dvě nezávislé mapy; rychlé použití presetu a změna barvy funguje v tmavém i světlém režimu, bez ořezu a bez ztracené editace.

## 7. Datový kontrakt a Backup V2

- V A rozhodnout podle aktuálního v5 čteče, zda je nutné nové schéma (pravděpodobně v6, ne článek semver). Přísný v5 čteč nesmí bezeztrátovost pouze předpokládat. Číst staré v1–v5 bez automatického přepisu; při nových formátech bezpečně odmítnout nekompatibilním klientem a ověřit SHA-256 skutečnou předchozí sestavou tam, kde se kontrakt mění.
- Při změnách doplnit validační limity, serializaci, equality/hash, obnovu, copy/clipboard, Duplikovat, export a úklid nepoužívaných aktiv. Stejné byte limity v UI i datové vrstvě; nemanipulovat s limitem 16 MiB/63 map bez předchozího schválení a ověření.
- Knihovní prostředky, oblíbené a vlastní šablony zahrnout do Mastermind Backup V2. V A určit nejmenší bezpečné rozšíření modulového adaptéru, členství a validačního kontraktu. Nevkládat libovolné soubory do adresáře `managed/maps` bez úpravy jeho striktních pravidel. Není dovoleno oslabit verifikaci ani měnit sdílený Backup/Restore engine bez doložené nutnosti a souhlasu.
- Staré zálohy načíst/obnovit, zachovat chování selektivní obnovy, odmítnout nové nekompatibilní varianty bezpečně. Cache pouze regenerovat, neobnovovat jako autoritativní data. Zotavení a externí konflikt či zmrazení během backup/restore nesmí přijít o nově připojené prostředky.

## 8. Checkpointy a navržený rozpočet

| Blok | Výsledek | Cílené ověření |
|---|---|---|
| A — audit a kontrakt | Baseline v5, přesný model stylů, importní formát/počet prostředků, jednoduché UX mockupy | stávající save/load, export, backup relevantní cesty |
| B — grafika a presety | MM-GS-01/02 | import vadného obrázku, oblíbené, aplikace, export, přenos |
| C — dědění a UX | MM-GS-03/04 | precedence, přesun větve, Undo/Redo, šablona, vizuál |
| D — integrace a kandidát | schéma, backup/restore, cílená regrese a UI | starý/nový dokument, obnova, jeden 200uzlový scénář |

Navržené testy: 3 malé mapy (10–25 uzlů, více listů, vztahy a přílohy), jeden reprezentativní dokument 200 uzlů; 1–2 testy vadného importu a obnovitelnosti každého nového typu dat. Jeden průchod všemi strukturami pro řešení stylů, vizuální výběr Mind/Tree/Organization a kombinovaná větev. Reálné screenshoty běžného a malého okna, světlo/tma, 100 a 150 % DPI; skutečný vyšší DPI podle dostupnosti. Porovnat rychlost otevření a změny celého motivu se stejnou baseline mapou; případný měřitelný výrazný regresní dopad řešit, nestanovovat nepodložené limity. Odhad cílených testů 5–10 min/blok, závěrečné relevantní ověření do 15 min bez buildu, před vydáním regrese podle AGENTS.md a samostatného souhlasu. Bez masivních náhodných generátorů a plošných UI sad, pokud je změna nevyžaduje.

## 9. Definition of Done

- [ ] Vlastní ikona, paleta, preset i šablona použitelné v reálném editoru a přenosné.
- [ ] Knihovna a rychlá paleta nekomplikují původní práci; smíšený výběr je srozumitelný.
- [ ] Dědění včetně lokální výjimky a resetu funguje přes všechny struktury; Undo/Redo a export zachovávají výsledný vzhled.
- [ ] Staré mapy a zálohy zůstávají bezpečně čitelné; nové mapy nepouštějí starou verzi do nebezpečného zápisu.
- [ ] Backup/restore, copy/paste, zrušení a konflikty jsou ověřeny v dotčených cestách.
- [ ] Izolovaný kandidát, skutečná vizuální kontrola a samostatná schvalovací brána.

## Práce, předání a vydání

- Před zahájením přečíst aktuální AGENTS.md a relevantní dokumentaci, ověřit Git status, vzdálenou větev, baseline a že jiný agent v projektu nepracuje. Bez schválení nevytvářet worktree/klon ani neprovádět pull.
- Po schválení zadání realizovat bloky plynule. Každý dokončený blok sestavit, cíleně ověřit a dokumentovat v tomto souboru; commit/push na pracovní větev pouze v rámci odsouhlaseného oprávnění. Nepřidávat nové funkce či zátěžové testy mimo rozpočet bez souhlasu.
- Při známém riziku ztráty dat zastavit dotčenou práci; běžné vady uvnitř rozsahu samostatně opravit a cíleně ověřit. Neopakovat plošnou kvalifikaci po každé kosmetické opravě.
- Na konci doložit Release win-x64, skutečně spuštěný izolovaný kandidát v `artifacts/mm-gs/candidate` s identitou buildu, snímky reálného UI, přehled PASS/FAIL/NOT RUN, případná omezení a postup regenerace. Nezapisovat do ostrého profilu ani nepoužít ostré mapy pro poruchové testy. Respektovat schválené postupy pro `artifacts/current` a kandidáty podle aktuálního AGENTS.md.
- Autorské ověření nenahrazuje nezávislé review. Praktické vyzkoušení a schválení vydání jsou samostatné brány; kompletní relevantní regrese před vydáním dle AGENTS.md a odsouhlaseného rozpočtu. Verze, CHANGELOG, main a produkční build měnit až při schváleném vydání. Čísla sdílených komponent určit podle skutečného diffu; bez zbytečných změn.
- Žádné automatické vydání ani rozsah navíc. Nové RH-ID přidělit jen v souladu s roadmapou, nikoliv v tomto plánu.

## Stav předání

| Oblast | Stav |
|---|---|
| Plán MM-GS | Schválen a zapracován (25. 12. 2026) |
| Implementace, migrace v6, Backup V2 | DONE (`MM-GS-01` až `MM-GS-05`) |
| Kvalifikace (`MM-GS`, `MM-NC`, `MM-DS`, `MM-MODEL`) | PASS (18/18, 0 varování, 200 uzlů: 3 ms) |
| Vydání Mastermind `0.6.0` na `main` a `artifacts/current` | RELEASED (25. 12. 2026) |
| Review fix `0.6.1` (`MM-GS-RF`, `MM-RV-01` až `MM-RV-06`) | RELEASED (25. 12. 2026, [report](MASTERMIND_0_6_1_REVIEW_FIX.md)) |

**Další krok:** etapa 0.6.0 včetně opravného vydání `0.6.1` je uzavřena a vydána.
