# Mastermind 0.7.0 — Document Management (MM-DM)

**Projekt:** Boomhomer/RadimHub · RadimHub.Mastermind  
**Stav:** vydáno 26. 12. 2026 jako Mastermind 0.7.0, téhož dne opravy 0.7.1 a 0.7.2, vše sloučeno do `main`; rozsah, testy a akceptace schváleny 25. 12. 2026 ([oddíl 0](#0-schválené-zadání-25-12-2026)), výsledky a známá omezení jsou ve [Stavu předání](#stav-předání).  
**Základ:** vydaný Mastermind 0.6.2 (`main` `4d0aa1a`), `.mmind` v6.  
**Větev:** `claude/project-thread-p1hsv5`.  
**Zdroj:** [ROADMAP.md – Mastermind](ROADMAP.md#mastermind--produktový-plán-po-rh-081-schváleno-17-12-2026), [RH-065, zejména §6](MASTERMIND_RH065.md), [0.6.0 Graphics & Styles](MASTERMIND_0_6_0_PLAN.md), [MM-NC 0.5.0](MASTERMIND_NODE_CONTENT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílem je funkční kandidát, nikoli pouze mockup. Kontrakty 0.6.0 přečíst ze skutečného výsledku, nepředpokládat dosud nerealizované schéma.

## 0. Schválené zadání (25. 12. 2026)

Rozsah, testy a akceptaci schválil Radim 25. 12. 2026. Oddíly 1 až 9 jsou původní podrobný návrh, 26. 12. 2026 sjednocený s tímto oddílem; kdyby se přesto lišily, platí tento oddíl. Technická zjištění vycházejí z `main` `4d0aa1a` (Mastermind 0.6.2, `.mmind` v6); pokud se kód změnil, před zahájením je ověř.

**Kde se programuje (změna 26. 12. 2026):** Mastermind 0.7.0 dokončí cloudové vlákno projektu RadimHUB na větvi `claude/project-thread-p1hsv5`, kde je i průběžný „Stav předání“. Agent na PC spouští jen připravené kontroly na Windows. Průběžné commity, push na tuto větev a otevření pull requestu jsou schváleny; sloučení a vydání se schvalují zvlášť. Platí pravidla v [AGENTS.md](../AGENTS.md), sekce Střídání agentů. Zkušební sestavení používá oddělená data (`-p:MastermindCandidate=true`).

Testy `PlatformSbTests` (`workspace`, `Document`, `Apply`) a `PlatformSb3Tests` (`Document`, `Apply`) hledají v Mastermindu tato jména přes reflexi; při přejmenování je uprav a spusť.

### Co udělat

#### 1. Více otevřených map
- Horní záložky map s názvem, označením neuložených změn a zavřením. Nejvýš 8 najednou; při dosažení limitu nic nezavírej automaticky, jen to oznam.
- Každá mapa má vlastní historii, výběr, aktivní list, zoom a posun, zdrojový soubor, revizi a stav uložení. Editor a renderer zůstávají jedny, neklonuj celý `Workspace`.
- Otevření už otevřeného souboru aktivuje jeho záložku. Uložit jako do souboru otevřeného v jiné záložce odmítni.
- Totožnost souboru určuje fyzická cesta bez ohledu na velikost písmen, ne GUID dokumentu; dvě kopie mohou mít stejný GUID.
- Odkaz do jiné mapy ji otevře nebo aktivuje. Pokud cíl není dostupný, výchozí mapa zůstane beze změny.
- Zkratky: Ctrl+PageUp/PageDown přepíná mapy, Ctrl+F4 zavírá mapu, Ctrl+S ukládá jen aktivní. Ctrl+Tab, Ctrl+W a Ctrl+číslice zůstávají Shellu.

#### 2. Ukládání a zotavení
- Samostatná zotavovací kopie pro každou neuloženou mapu, i neaktivní. Starší kopie nesmí přepsat novější.
- Kopii odstraň až po úspěšném uložení nebo zahození právě té mapy. Starou `recovery.mmind` načti bez ztráty.
- Po pádu nabídni každou mapu zvlášť včetně času a případného konfliktu. Originál nikdy nepřepiš automaticky.
- Při zavření projdi všechny neuložené mapy (Uložit / Neukládat / Zrušit). Selhání jedné mapy nesmí ztratit ostatní.
- Zmrazení při obnově a ukončení Shellu musí platit pro všechny otevřené mapy.

#### 3. Knihovna a hledání
- Podskupiny se stabilním ID a ochranou proti cyklu; stávající názvy skupin převeď beze ztrát. Přesun do skupiny nemění soubor.
- Štítky map (oddělené od štítků uzlů), pohledy Všechny, Naposledy otevřené, Oblíbené, Skupiny, Archiv a Koš.
- Přepínání seznam/dlaždice. Miniatury skutečného listu načítej postupně, s omezenou cache mimo zálohu.
- Hledání v názvech map a listů, textech a podtitulcích uzlů, štítcích, stavu, poznámkách a vlastních polích. Neprohledávej obsah příloh. Kliknutí otevře mapu na nalezeném uzlu.
- Nedostupná nebo poškozená mapa nesmí zablokovat zbytek knihovny ani UI.

#### 4. Archiv, koš a externí mapy
- Archiv a koš jsou stav v katalogu; soubor zůstává ve spravované složce a v Backup V2.
- Obnova z koše při shodě názvu nic nepřepíše. Trvalé smazání jen ručně z koše, po potvrzení s názvem mapy, a jen uvnitř spravované složky.
- Odebrání externí mapy smaže pouze položku katalogu, nikdy soubor.
- Přidání existující mapy rozlišuje spravovanou kopii a odkaz. Přejmenování a duplikace podle plánu, oddíl 6.
- Otevřenou mapu nejdřív bezpečně vyřeš, teprve potom ji archivuj, přejmenuj nebo smaž.

#### 5. Backup V2
- Záloha a obnova zachová skupiny, štítky, archiv, koš, vlastní ikony, šablony a palety. Zálohy z 0.5.0 až 0.6.2 zůstanou obnovitelné.

### Co není součástí

- Otevírání `.mmind` z Průzkumníka (asociace Windows): **nápad do budoucna**, zapsáno v `docs/ROADMAP.md`. Shell je jednoinstanční, ale `OnStartupNextInstance` předané argumenty zatím ignoruje, takže bude potřeba malá úprava Shellu.
- Zálohování `workspace.json`: také nápad do budoucna.
- Automatické znovuotevření záložek, automatické čištění koše, nové formáty 0.8.0, zvyšování limitů a změny Shellu.

### Technická zjištění z kódu

- `Workspace.cs` a `Workspace.Files.cs` drží jedinou `history`, `source`, `draft` a `recovery.mmind`. Na jedné mapě stojí i `HasUnsavedChanges`, `SaveForAppClose`, `DiscardForAppClose`, `PrepareClose`, `TryFreeze`, `Thaw` a `WriteDraft`; všechny musí projít celou sadu map.
- Katalog je buď `library.json`, nebo `library.mmpack` (při vlastních ikonách či šablonách). Nová pole musí fungovat v obou.
- `Library.Read` neznámá pole tiše ignoruje, takže 0.6.2 by při zápisu zahodila skupiny i stav koše. Před převodem ulož ověřenou kopii původního katalogu. Nedávej ji do `managed/maps`: `MastermindTransfer.ValidateLiveNames` tam cizí soubory odmítne a záloha by selhala.
- Limit 63 spravovaných map zůstává a zahrnuje i archiv a koš. V UI to srozumitelně oznam.
- Dnešní „Odebrat z knihovny“ nechá spravovaný soubor na disku bez položky. Takové soubory nemaž; pokud nějaké existují, uveď je v předání.

### Testy

- Data: 3 otevřené mapy po 10–30 uzlech, jedna s 200 uzly, více listy a přílohou, knihovna s 20 spravovanými mapami (včetně archivu a koše) a 3 externí odkazy, z toho 1 nedostupný. Nepoužívej Radimův ostrý profil ani jeho mapy.
- Po každém bloku cílené testy do 10 minut, na konci dotčené testy Mastermindu a Backup V2 do 15 minut bez sestavení. Plnou regresi nespouštěj, patří před vydání.
- Povinná vizuální kontrola: světlý a tmavý motiv, malé a maximalizované okno, 100 % a 150 % DPI, více záložek, dlouhé názvy. Co neověříš, označ NOT RUN.

### Hotovo, když

Zaškrtnuté body prošly automatickými testy v cloudu (Wine), poslední dva kontrolou na Windows 26. 12. 2026. Nalezené chyby jsou ve [Stavu předání](#výsledky-kontroly-na-windows-26-12-2026).

- [x] Tři mapy (dvě uložené, jedna nová) fungují nezávisle a Ctrl+S uloží jen aktivní.
- [x] Po simulovaném pádu se obnoví dvě neuložené mapy a SHA-256 originálů se nezmění.
- [x] Konflikt revize, selhání zápisu a zrušení zavření nezpůsobí ztrátu dat.
- [x] Knihovna z 0.6.2 se převede beze ztrát v obou podobách katalogu.
- [x] Fungují dvě úrovně skupin, štítky, dlaždice a hledání, které otevře uzel v jiné mapě.
- [x] Archiv, koš i obnova při shodě názvů nezmění obsah map; odebrání externího odkazu nesmaže soubor.
- [x] Záloha a obnova do druhého profilu projde na Windows a mapy z koše se neobjeví mezi aktivními.
- [x] Vizuální kontrola je hotová a plán obsahuje „Stav předání“ s výsledky PASS / FAIL / NOT RUN.

### Oprávnění

Schváleny jsou průběžné commity a push na pracovní větev a otevření pull requestu. Sloučení do `main`, zvýšení verze, CHANGELOG a vydání schvaluje Radim zvlášť. Při nutné změně rozsahu nebo riziku ztráty dat se zastav a zeptej se.

## 1. Uživatelský scénář a cíl

Radim pracuje na několika mapách zároveň, potřebuje přejít z architektury aplikace do roadmapy pomocí dokumentového tabu, najít mapu podle obsahu, uspořádat vlastní knihovnu a otevřít externí .mmind bez vytváření kopie. Hotový projekt archivuje, z koše případně obnoví špatně odebranou vlastní mapu. Při zavření nebo pádu neztratí změny ani jednu z otevřených map.

**Nutné:** více otevřených map, bezpečné relace a zotavení, podskupiny, štítky dokumentů, seznam/dlaždice s miniaturami, hledání napříč knihovnou, archiv a koš, evidence externích map.
**Mimo rozsah:** asociace `.mmind` ve Windows a záloha `workspace.json` (nápady do budoucna, oddíl 0), automatická obnova všech otevřených map po restartu, automatické mazání koše, cloud, sdílení map, paralelní editace mezi uživateli, synchronizace NAS, redesign Shellu, nové importní/exportní formáty 0.8.0. Nový typ dokumentu nebo vyšší limity velikosti/knihovny nejsou součástí bez schválení.

## 2. Výchozí technické zjištění (stav před 0.7.0)

- [Workspace.cs](../src/Modules/Mastermind/Workspace.cs) drží jednu `History`, výběr, `Viewport`, geometrii a společné ovládací prvky; [Workspace.Files.cs](../src/Modules/Mastermind/Workspace.Files.cs) má jediný `source`, `draft`, timer 5000 ms, zotavovací cestu a Save/Confirm/PrepareClose/TryFreeze/Thaw.
- [Workspace.Documents.cs](../src/Modules/Mastermind/Workspace.Documents.cs) naviguje uvnitř dokumentu a přes odkazy; ty nesmí při přechodu mezi mapami zahodit jiné relace.
- [Library.cs](../src/Modules/Mastermind/Library.cs): `LibraryEntry(Path, Group, Favorite, Opened)`, vyhledávání podle názvu, atomický zápis katalogu, validace unikátních cest. [ManagedMaps.cs](../src/Modules/Mastermind/ManagedMaps.cs): spravovaná složka `managed/maps`, limit 63 map; externí plná cesta odlišena od relativního jména spravované mapy.
- [MapFile.cs](../src/Modules/Mastermind/MapFile.cs) validuje aktuální `.mmind` v6, limit 16 MiB, revize zdroje prostřednictvím SHA-256, ochrana před přepsáním konfliktu. [MastermindTransfer.cs](../src/Modules/Mastermind/MastermindTransfer.cs) používá `mastermind.maps`, validuje členy a reference při záloze i selektivní obnově.
- [WorkspaceLayout.cs](../src/Modules/Mastermind/WorkspaceLayout.cs): `workspace.json` schéma 1, mimo spravovaný adresář a mimo Backup V2; chrání soubor nezávislou revizí.
- Shell je jednoinstanční; ukončení a zmrazení modulu musí projít všechny otevřené mapy (oddíl 0, Technická zjištění).

Nepřepisovat celý Workspace; oddělit pouze stav, který se musí lišit pro jednotlivé dokumenty, a zachovat jeden editor a autoritativní doménové příkazy.

## 3. MM-DM-01 — Dokumentová relace, navigace a identita

### Tři úrovně

| Úroveň | Umístění a význam |
|---|---|
| Shell | Jedna záložka modulu Mastermind |
| Mastermind | Horní řádek otevřených dokumentů, knihovna, nový/otevřít |
| Aktivní mapa | Stávající spodní záložky listů, plátno, inspektor a nástroje |

- Kompaktní taby map s názvem, indikátorem dirty/zotavení a zavírací akcí. Přepnutí uloží či uzavře rozpracovanou inline editaci korektním příkazem a aktivuje vlastní historii, výběr, aktivní list, zoom/posun a případné stavy dokumentové navigace. Společný motiv aplikace a layout panelů zůstávají globální pro modul.
- Stav relace obsahuje `History`, aktuální Map, identitu relace, Source/Revision, dirty/recovery stav, aktivní list a bezcenné UI cache oddělené od zdroje dat. Jeden aktivní renderer; neklonovat celý Workspace pro každý tab. Neaktivní relace mohou uvolnit odvozenou geometrii a bitmapy, nesmí ztratit editace či Undo/Redo.
- Totožnost souboru porovnávat normalizovanou podporovanou cestou a bezpečně zjištěnou identitou, pokud ji současná I/O vrstva poskytuje; respektovat case-insensitive Windows a alias stejného souboru. Dokument GUID není náhradou cesty: dvě nezávislé fyzické kopie mohou sdílet ID. Při konfliktu identity nepovolovat druhého zapisovatele pro tentýž fyzický soubor; u různých kopií se shodným ID zobrazit vysvětlení a bezpečnou volbu.
- Otevřít již otevřenou mapu znamená aktivovat existující relaci. Nové okno/tabs nejsou samostatné zápisové procesy.
- Ctrl+S ukládá pouze aktivní mapu; Ctrl+PageUp/PageDown přepíná mapy, Ctrl+F4 zavírá aktivní mapu. Ctrl+Tab, Ctrl+W a Ctrl+číslice patří Shellu. Zkratky nekradou fokus editoru poznámek či textových polí. Nabídnout přístupné ovládání myší i klávesnicí.
- Interní odkaz na jiný dokument jej otevře/aktivuje a přejde na stabilní ID listu a uzlu. Při nedostupném cíli nezavře výchozí mapu ani nenahradí její editor.
- Nejvýš 8 otevřených map. Při dosažení limitu se nic nezavírá automaticky, jen se to oznámí.

**Akceptace:** tři současně otevřené mapy, jedna nová bez souboru a dvě uložené; změny historie a výběru jsou nezávislé. Otevírání téže cesty, navigace odkazy a Ctrl+S nezamění cílový dokument.

## 4. MM-DM-02 — Ukládání, konflikt, zotavení, lifecycle

- Převést dosavadní Save/Confirm/Source/Revision a zotavovací mechanismus na per-relaci. Zachovat stávající ochranu proti neplatné revizi a zápisu během zmrazení. Nevytvářet druhý mechanismus ukládání map.
- Oddělené zotavovací kopie identifikované stabilní relací a odpovídající revizí původního zdroje. Přesné umístění a index zotavení zvolit po auditu současného recovery.mmind; zajistit zpětné čtení staré zotavovací kopie nebo jasný nedestruktivní import. Nevyměňovat přílohy či cestu při přepnutí aktivního tabu.
- Timer nebo plánovač vytváří zotavení pro všechny dirty relace, ne pouze právě aktivní. Serializovat souběh save/autosave/close/backup; dokončený starší snapshot nesmí přepsat novější ani vyčistit dirty stav novějšího.
- Pokud storage selže, původní dokument a poslední ověřená zotavovací kopie zůstanou dostupné. Čistou recovery odstranit pouze po potvrzeném bezpečném save/discard konkrétní relace; ne při ukončení jiné mapy.
- Při restartu nabídnout jednotlivé zotavitelné dokumenty s identitou, časem a konfliktním stavem; otevření zotavené kopie neznamená automatický overwrite originálu. Automatické znovuotevření všech čistých tabů není podmínkou.
- Změnu externího souboru detekovat před zápisem, nabídnout reload (s ochranou neuložené práce), Uložit jako nebo explicitní bezpečné řešení stávajícího konfliktu. Save As za stejnou cestu řídit stávajícími pravidly ochrany souboru; při kolizi nedovolit tiché přepsání.
- Zavření dokumentu, modulu či celé aplikace: projít dirty relace, nabídnout Uložit / Neukládat / Zrušit, případně schválenou hromadnou volbu. Selže-li uložení jedné mapy, ponechat ji otevřenou, neztratit další. Při Zrušit zůstat v modulu; už úspěšně uložené mapy zůstávají platné.
- Restore gate/Knihovna: během obnovy nelze zapisovat, spouštět destruktivní operace ani nechtěně autosave přes obnovený zdroj. Koordinovat Freeze/Thaw a revize všech otevřených dokumentů; při nahrazení dat bezpečně zneplatnit staré zapisovací relace před novými akcemi.

**Akceptace:** simulovat pád se dvěma dirty mapami, nedostupný soubor a konflikt revize. Zotavit každou správnou relaci bez změny původních SHA-256. Ověřit zrušení zavření i neúspěšný zápis a souběh se zálohou.

## 5. MM-DM-03 — Knihovna dokumentů a hledání

- Zachovat existující `library.json` a jeho metadata map/uživatelských grafických prostředků z 0.6.0; rozšířit o stabilní identitu položky (nezávislou na jméně, cestě, skupině a GUID fyzického dokumentu), typ spravovaná/externí, skupinu, tagy, aktivní/archiv/koš a potřebné katalogové údaje.
- Podskupiny logické, ne fyzické přesouvání souboru při každém přeřazení. Jednoduchá hierarchie se stabilními ID a ochranou proti cyklu. Převod plochých názvů skupin deterministicky při migraci; zachovat původní názvy a členství. Přesun/rename skupiny nemění GUID dokumentu a cestu uloženého souboru.
- Navigace: Všechny, Naposledy otevřené, Oblíbené, Skupiny, Archiv, Koš; zřetelně oddělit galerii šablon od knihovny dokumentů. Štítky dokumentu nejsou štítky jeho jednotlivých uzlů. Seznam/dlaždice lze přepnout, s názvem, skupinou, štítky, dostupností a stavem; žádné výplňové údaje.
- Miniatury skutečného listu (výchozí první vhodný list) pomocí existující Geometry/Renderer, bez editorové mřížky a výběru. Lazy načtení, omezená cache svázaná s revizí/identitou, placeholder při chybě; invalidace po uložení nebo externí změně. Neexportovat cache do Backup V2.
- Hledání napříč knihovnou: metadata a text v dostupných mapách (název, list, text uzlu, podtitulek, štítky, textový stav, poznámky a textová vlastní pole). Nevytěžovat obsah binárních příloh ani nespouštět soubory. Použít jednoduchou cache odvozenou od revizí, nikoliv nový databázový engine. Výsledky nesou ID mapy/listu/uzlu, kliknutí otevře správnou relaci a naviguje, při zastaralém výsledku bezpečně aktualizuje.
- Externí soubory: zřetelný stav nedostupný/neověřený/poškozený, neodstraňovat automaticky. Vzdálené nebo nedostupné cesty neblokují UI; zkoumat pouze skutečně uživatelem přidané reference, zachovat dosavadní povolené úložné cesty. Neoznačovat NAS jako kvalifikovaný, pokud nebyl skutečně testován.

**Akceptace:** existující knihovna se beze ztráty načte, lze vytvořit dvě úrovně skupin, přidat štítky, přepnout dlaždice, najít uzel druhé mapy a otevřít výsledek; při chybějících mapách se zbytek knihovny načte.

## 6. MM-DM-04 — Správa map, archiv, koš a externí odkazy

| Operace | Chování |
|---|---|
| Přejmenovat | Identita zůstává; změna názvu a případná změna fyzické cesty musí být explicitní a konzistentní |
| Přesunout do skupiny | Pouze metadata |
| Duplikovat | Nový dokument/identity a správně přemapované vnitřní reference; původní nezměněn |
| Archivovat | Skryje z aktivního seznamu, zachová všechna data, umožní návrat |
| Koš | Obnovitelně odebere interně spravovaný dokument; zachová média, GUID, metadata a původní skupinu |
| Obnovit z koše | Bez přepsání stejnojmenné mapy, při kolizi nabídnout bezpečný cíl |
| Odstranit externí odkaz | Odebere pouze položku katalogu, nikdy původní soubor |
| Přidat existující | Záměrně rozlišit spravovanou kopii vs. odkaz; zachovat zdroj |

- U interních map preferovat logický stav v katalogu, který ponechá platný soubor uvnitř spravované kolekce a umožní znovupoužití stávajícího Backup V2. Skryté či smazané položky se nesmí samovolně objevit mezi aktivními mapami. Fyzický přesun pouze při konkrétní nutnosti a s bezpečným protokolem.
- Otevřený dokument archivovat/přejmenovat/odstranit jen po bezpečném vyřešení jeho relace a revize; změna cesty aktualizuje Source i katalogový lokátor, neodvozuje se z názvu. Při chybě zápisu metadata a soubor zůstanou konzistentní; neprovádět neatomický trik mazáním originálu.
- Nevratné odstranění pouze úmyslně z koše po potvrzení s konkrétním názvem a upozorněním, že archiv není záloha. Nikdy automatické či časové pročišťování, dokud uživatel nechválí politiku. Chránit sdílené nebo cizí soubory, fyzické odstranění výhradně v ověřeném spravovaném prostoru; zachovat data při chybě.
- Zahrnutí koše do zálohy: navržený jednoduchý výchozí režim zálohuje veškeré platné spravované mapy včetně archivu/koše a metadata stavu; koš se po obnově neobjeví jako aktivní. Externí reference zůstávají metadata; jejich originál není automaticky součástí backupu. Neplést s celkovou zálohou Shellu jiných dat.

**Akceptace:** přidat spravovanou kopii i externí odkaz, archivovat/vrátit, přesunout do koše, obnovit při kolizi, ověřit zachování originálních SHA-256 a členství. Chybná akce nad externím odkazem neodstraní fyzický soubor.

## 7. MM-DM-05 — Backup V2

Asociace `.mmind` a otevírání map z Průzkumníka nejsou součástí 0.7.0. Jsou zapsané jako nápad do budoucna v [ROADMAP.md](ROADMAP.md).

### Záloha/obnova

- Aktualizovat modulový `MastermindTransfer` podle skutečného formátu knihovny 0.6.0 a nových metadat skupin/archivu/koše. Zůstat u stávajícího Backup V2, zachovat ochrany validace a selektivní obnovy. Pro knihovnu s referencemi nepovolovat kandidát s chybějícím povinným spravovaným členem.
- Šablony, palety, vlastní ikony a přílohy z 0.6.0 nesmí v důsledku změny knihovny zmizet. Externí odkazy bez místních binárních dat se obnovují jako odkazy; cílový profil musí jasně rozlišovat jejich dostupnost. Uživatelův skutečný externí soubor se bez povolení nemění.
- `workspace.json` se nezálohuje, preference rozložení zůstávají lokální (nápad do budoucna, oddíl 0).
- Formát map zbytečně nezvyšovat, pokud změněna jen knihovna či relace. Verze knihovny/recovery se řídí jejich samostatnými kontrakty; při starých čtečích hrozících ztrátou nových polí prokázat round-trip nebo bezpečné odmítnutí. Čteč 0.6.2 neznámé položky tiše ignoruje, proto nový katalog odmítne a před převodem se uloží kopie původního.

## 8. Checkpointy a navržený testovací rozpočet

| Blok | Obsah | Brána |
|---|---|---|
| A — audit | Lifecycle, formát knihovny/recovery, Backup V2 po 0.6.0, UX tabů a knihovny, autoritativní identita | baseline; asociace a záloha `workspace.json` rozhodnutím z 25. 12. 2026 vypadly |
| B — relace | MM-DM-01/02 | 3 mapy, dirty, konflikt, zrušení a recovery |
| C — knihovna | MM-DM-03/04 | podskupiny, hledání, archiv/koš/externí metadata |
| D — integrace | MM-DM-05, vizuál, kvalifikace | obnova, izolovaný kandidát |

Reprezentativní dataset: 3 otevřené mapy po 10–30 uzlech, jedna mapa 200 uzlů s více listy a přílohou, knihovna cca 20 spravovaných map (včetně koše/archivu) a 3 externí reference, z toho jedna nedostupná. Ověřit import z reálného starého `library.json` a backup před změnou, obnovu do druhého profilu, chybu zápisu/kolizi, skutečný případ dvou zotavených map. Výkon: čas přepnutí dokumentu, zobrazení knihovny a hledání stejné fixture; miniatury se nesmí generovat celé synchronně. Nezvyšovat skutečné limity na základě stresu nesouvisejícího s používáním. UI světlo/tma, malé/běžné/max okno, 100/150 % DPI, více tabů a dlouhé názvy. Navržený čas cílených testů 5–10 min/blok, závěrečné relevantní ověření do 15 min bez buildu; fyzický NAS vyžádat pouze podle schváleného scénáře, kompletní relevantní regrese před vydáním dle AGENTS.md. Rozpočet je schválený v oddílu 0.

## 9. Definition of Done

- [ ] Relace dokumentů jsou nezávislé včetně dirty, historie, listů, recovery a konfliktu.
- [ ] Správa skupin, štítků, náhledů, vyhledávání, archivu/koše funguje nad stejnou knihovnou.
- [ ] Smazání externího odkazu nikdy nesmaže originál; koš je obnovitelný a kolize bezpečné.
- [ ] Knihovna, mapy a grafické prostředky přežijí backup/restore bez ztrát; záloha `workspace.json` není součástí 0.7.0.
- [ ] Ověřená kompatibilita, izolovaný kandidát a skutečná vizuální i funkční kontrola.

## Práce, předání a vydání

- Před zahájením přečíst aktuální AGENTS.md a relevantní dokumentaci, ověřit Git status, vzdálenou větev, baseline a že jiný agent v projektu nepracuje. Bez schválení nevytvářet worktree/klon ani neprovádět pull.
- Po schválení zadání realizovat bloky plynule. Každý dokončený blok sestavit, cíleně ověřit a dokumentovat v tomto souboru; commit/push na pracovní větev pouze v rámci odsouhlaseného oprávnění. Nepřidávat nové funkce či zátěžové testy mimo rozpočet bez souhlasu.
- Při známém riziku ztráty dat zastavit dotčenou práci; běžné vady uvnitř rozsahu samostatně opravit a cíleně ověřit. Neopakovat plošnou kvalifikaci po každé kosmetické opravě.
- Na konci doložit Release win-x64, skutečně spuštěný izolovaný kandidát v `artifacts/candidates/mastermind/app` s identitou buildu, snímky reálného UI, přehled PASS/FAIL/NOT RUN, případná omezení a postup regenerace. Nezapisovat do ostrého profilu ani nepoužít ostré mapy pro poruchové testy. Respektovat schválené postupy pro `artifacts/current` a kandidáty podle aktuálního AGENTS.md.
- Autorské ověření nenahrazuje nezávislé review. Praktické vyzkoušení a schválení vydání jsou samostatné brány; kompletní relevantní regrese před vydáním dle AGENTS.md a odsouhlaseného rozpočtu. Verze, CHANGELOG, main a produkční build měnit až při schváleném vydání. Čísla sdílených komponent určit podle skutečného diffu; bez zbytečných změn.
- Žádné automatické vydání ani rozsah navíc. Nové RH-ID přidělit jen v souladu s roadmapou, nikoliv v tomto plánu.

## Stav předání

Kód napsalo cloudové vlákno projektu RadimHUB, stav k 26. 12. 2026. Opravy chyb z kontrol na Windows jsou v commitech `2070c6f`, `cc8837d` a `1e5538b`. Celé řešení včetně zkušebního sestavení Shellu se sestaví bez chyb.

| Oblast | Stav |
|---|---|
| Blok B: záložky, relace, ukládání, zotavení | Hotovo, testy v cloudu PASS |
| Blok C: knihovna, skupiny, štítky, hledání, archiv, koš, odkazy | Hotovo, testy v cloudu PASS |
| Blok D: Backup V2 a dotčené testy | Windows: záloha a obnova PASS, `--mastermind` po opravě testu PASS 4/4 |
| Vizuální kontrola | Cloud: hotová pro 100 % a 150 %, světlý a tmavý motiv, malé a běžné okno. Windows: chyby 1, 2, 3, 5 a 6 opravené; chyba 4 v inspektoru a chyba 8 opravené v `cc8837d`, na Windows PASS. Drobná chyba 9 (uříznutý text při výběru více témat) opravená v `0d9393b`, v běžící aplikaci PASS při 100 % i 150 %. Chyba 10 (kolečko nad Poznámkou a seznamy) opravená v `662fdc8` a pro dlouhou poznámku doplněná v `9d277ff`, v běžící aplikaci PASS při 100 % i 150 %. Chyba 11 (kurzor v Poznámce při psaní skočil na začátek) opravená v `52bb5fd`, psaní v běžící aplikaci PASS při 100 % i 150 % |
| Spuštění zkušebního sestavení na Windows | PASS před opravami i s nimi (`379850c`, `47b6e64`, `0d9393b`) |
| Nezávislé review | NOT RUN, Radim schválil vydání bez něj |
| Vydání Mastermind 0.7.0, `main` a `artifacts/current` | HOTOVO 26. 12. 2026 (`b37a920`) |

### Výsledky testů v cloudu

Testy běžely přes Wine ve zkušební kopii. V ní byly vypnuté kontroly oprávnění složek v `RestoreGate` a `PrivateBackupDirectory`, protože je Wine neumí splnit, a uvolnění písma v `HubHome`. Repozitář tyto úpravy neobsahuje, takže ochranu složek ověří až Windows.

| Přepínač | Výsledek |
|---|---|
| `--mastermind-dm` (nový) | 7 z 7, při 100 % i 150 % |
| `--mastermind-model`, `-ds`, `-gs`, `-gs-rf`, `-gs-storage` | 1/1, 6/6, 5/5, 4/4, 1/1 |
| `--mastermind-backup` | 1 z 1 |
| `--mastermind-nc` | 5 z 6; NC-01 potřebuje archivovanou DLL 0.4.0 v `artifacts/mm-nc/baseline-0.4.0/` |
| `--mastermind` | 3 ze 4; „MM-02 v Shellu“ končí na řádcích 677 a 736, stejně jako nezměněný `main` ve stejném prostředí. Část s novým oknem knihovny prošla, část za řádkem 736 NOT RUN |
| `--plat-sb1`, `--plat-sb3` | 16 z 18 a 7 z 7; oba testy F04 (Singularity ZIP, Prism) selhávají stejně i na nezměněném `main` |

Po převzetí `main` `11d8a3e` (katalog ikon, Controls 0.7.0) se vše znovu sestavilo a `--mastermind-dm`, `-gs`, `-nc`, `--mastermind` a `--mastermind-backup` dopadly stejně. Ostatní přepínače se neopakovaly: `main` změnil ve sdíleném kódu jen přidané soubory katalogu, které Mastermind nepoužívá.

Po převzetí `main` `6626752` (vydaný Memoir 0.2.0) se vše znovu sestavilo a `--mastermind-dm`, `--mastermind-backup`, `--plat-sb1` a `--plat-sb3` dopadly stejně. Sdílený kód se nezměnil, proto se ostatní přepínače neopakovaly.

Po opravách v `2070c6f`: `--mastermind-dm` 7/7 při 100 % i 150 %, `--mastermind` poprvé celý 4/4, `-backup` 1/1, `-gs` 5/5, `-nc` 5/6 (chybí jen archivovaná DLL), `--plat-sb1` 16/18 (stejné dva testy F04), `--plat-sb3` 7/7. Zkušební sestavení Shellu se v cloudu sestavilo. `-model`, `-ds`, `-gs-rf` a `-gs-storage` se neopakovaly, opravy se týkají jen ovládání a vzhledu.

Po opravách inspektoru v `cc8837d`: `--mastermind-dm` 7/7 při 100 % i 150 %, `--mastermind` 4/4, `-backup` 1/1, `-gs` 5/5, `-nc` 5/6 (chybí jen archivovaná DLL). Zkušební aplikace poprvé běžela i v cloudu a celý inspektor vybraného tématu v ní byl prohlédnut shora až dolů při 100 % i 150 % v tmavém motivu. Inspektor pro vztah, objekt, více témat a prázdné plátno prošel testem a snímky při obou měřítkách.

Po převzetí `main` `dac81d6` (knihovna PDF pro Scribe, Mastermind ji nepoužívá, a opravy dokumentů) se vše znovu sestavilo a `--mastermind-dm` při 100 % i 150 % a `--mastermind` prošly celé.

Po převzetí `main` `2094545` (vydaný Scribe 0.1.0, Shell 1.1.0) se vše znovu sestavilo včetně zkušebního Shellu. Prošly `--mastermind-dm` 7/7 při 100 % i 150 %, `--mastermind` 4/4, `-backup` 1/1, `-gs` 5/5 a `--plat-sb3` 7/7; `-nc` 5/6 a `--plat-sb1` 16/18 selhávají v cloudu na stejných testech jako dřív.

Hledání ve 21 mapách trvá ve zkušebním prostředí asi 50 ms, opakované 3 ms. Plná regrese: viz „Výsledky plné regrese“.

### Výsledky kontroly na Windows (26. 12. 2026)

Testovaný commit `1583cdb`, Windows 11 Home 26H2 (build 26300), 2560 × 1440. Pozdější commity větve do `9fb7b0f` přidaly jen Memoir 0.2.0 z `main` a dokumenty; kód Mastermindu ani sdílený kód nezměnily, ale na Windows se s nimi netestovalo. Kód se neměnil. Zkušební sestavení běželo s oddělenými daty a vytvořenými mapami; ostrý profil se nezměnil.

| Přepínač | Výsledek |
|---|---|
| `--mastermind-dm` | PASS 7/7; hledání ve 21 mapách 43 ms, znovu 3 ms |
| `--mastermind-model`, `-ds`, `-gs`, `-gs-rf`, `-gs-storage` | PASS 1/1, 6/6, 5/5, 4/4, 1/1 |
| `--mastermind-nc` | PASS 6/6 včetně NC-01 |
| `--mastermind-backup` | PASS 1/1 |
| `--mastermind` | **FAIL** 3/4: „MM-02 v Shellu“ končí na řádku 677, i samostatně. Zbytek testu včetně řádku 736 NOT RUN |
| `--plat-sb1` | PASS 18/18 včetně obou testů F04 |
| `--plat-sb3` | 6/7 při souběhu tří sad: F09.1 trval 1365 ms místo nejvýše 600 ms. F09.1 samostatně PASS 3× ze 3 |

| Ruční kontrola ve zkušební aplikaci | Výsledek |
|---|---|
| Data ve vedlejší složce `data` | PASS |
| Tři mapy, Ctrl+PageUp/PageDown, Ctrl+S jen aktivní, Ctrl+F4, limit 8 map | PASS |
| Ukončení procesu se dvěma neuloženými mapami: obě kopie nabídnuty, SHA-256 originálů beze změny | PASS |
| Soubor změněný jiným programem: Zrušit nic nepřepsalo, Ano uložilo nový soubor. Volba Ne NOT RUN | PASS |
| Skupiny a podskupiny, štítky, oblíbené, dlaždice, hledání v obsahu, otevření nálezu klávesou Enter i v archivované mapě | PASS |
| Archiv, koš, obnova při shodě názvu (přidá „(2)“), trvalé smazání, přidání a odebrání odkazu | PASS |
| Otevření mapy nebo nálezu dvojklikem v okně Knihovna map | **FAIL**, chyba 1 |
| Záloha a obnova do prázdného druhého profilu: všech 6 souborů Mastermindu bajtově shodných, archiv a koš zůstaly mimo aktivní mapy | PASS |
| Vzhled 100 %, světlý a tmavý, malé a maximalizované okno, znaky ★ a ▾ | PASS kromě chyb 2, 3, 5 a 6 |
| Vzhled 150 %, světlý a tmavý, malé a maximalizované okno | **FAIL**, chyba 4; okno Knihovna map PASS kromě chyby 3 |

#### Nalezené chyby a jejich opravy

Chyby 1 až 7 řeší `2070c6f`. Ověření na Windows: 1, 2, 3, 5, 6 a 7 PASS, 4 v inspektoru nejdřív **FAIL**, po další opravě `cc8837d` PASS; podrobnosti v oddílech s výsledky níže.

1. **Dvojklik na kartu v okně Knihovna map nic neotevřel.** Karta je odvozená od tlačítka a to událost `DoubleClick` nehlásí. Teď pozná druhý stisk sama a mapu otevře po uvolnění tlačítka. Nový test posílá skutečné zprávy myši.
2. **Prázdný pohled ukazoval předchozí mapu.** `MapBrowser.Show` zrušil výběr bez události `SelectionChanged`. Teď ji vyvolá; nový test hlídá prázdnou skupinu.
3. **Světlý posuvník v tmavém motivu.** Seznam karet používá sdílený `PanelScroll`, seznam skupin a postranní seznam map tmavý motiv Windows. Wine motivy posuvníků nekreslí, takže výsledek ukáže až Windows.
4. **Oříznuté texty při 150 %.** Rozměry editoru byly zapsané pro 100 % a s měřítkem se nepřepočítaly. `Workspace` teď používá přepočet WinForms podle DPI a výšky řádků seznamu se počítají podle měřítka. Snímky z cloudu při 150 % jsou v pořádku v obou panelech.
5. **Filtr skupin v levém panelu** měl pevnou výšku 74 px, teď se řídí obsahem.
6. **Pole Preset v inspektoru** se překreslilo jako položka seznamu, nejspíš proto, že se při každé změně výběru plnilo znovu a zavřené pole pak kreslily Windows samy. Teď se plní jen při skutečné změně a potom se celé překreslí. V cloudu se chyba neprojevila, takže opravu ověří až Windows.
7. **Test „MM-02 v Shellu“** byl zastaralý, aplikace se chovala správně. Od 0.6.0 první Escape schová plovoucí paletu, proto režim soustředění zůstal zapnutý a další kontroly neseděly. Velikost tématu se od 0.6.0 ukládá jako úprava stylu; test to teď počítá také.

Neobjasněné: první spuštění zkušební aplikace se po půl minutě řádně zavřelo, bez záznamu o pádu. Na počítači se tehdy pracovalo, takže ji mohl zavřít uživatel. Znovu se to nestalo.

**NOT RUN:** skutečný NAS, vysoký kontrast, mapa s 200 uzly a přílohou ve spuštěné aplikaci, ruční obnova staré zálohy z 0.5.0 až 0.6.2 (automatické testy PASS). Plná regrese proběhla později, viz „Výsledky plné regrese“. Prism a Pathfinder se do druhého profilu neobnovovaly: aplikace v prázdném profilu vyžádala zrušení jejich výběru.

Snímky z této první kontroly už neexistují.

#### Výsledky ověření oprav na Windows (26. 12. 2026)

Testovaný commit `379850c`, stejný počítač, jeden monitor 2560 × 1440. Kód se neměnil. Nové zkušební sestavení běželo s oddělenými daty: 40 vytvořených map a 30 skupin.

| Přepínač (po jednom, při 100 %) | Výsledek |
|---|---|
| `--mastermind-dm` | PASS 7/7 |
| `--mastermind` | PASS 4/4 včetně „MM-02 v Shellu“ |
| `--mastermind-backup` | PASS 1/1 |
| `--mastermind-gs` | PASS 5/5 |
| `--mastermind-nc` | PASS 6/6 |

| Ruční kontrola | Výsledek |
|---|---|
| Dvojklik v seznamu, dlaždicích i nálezu hledání otevře mapu, jeden klik jen vybere (chyba 1) | PASS |
| Prázdný Archiv a prázdná skupina: bez popisu předchozí mapy, Otevřít a Akce s mapou neaktivní (chyba 2) | PASS |
| Tmavé posuvníky karet, skupin i postranního seznamu map, 100 % i 150 % (chyba 3) | PASS |
| Okno Knihovna map, 100 % i 150 %, světlé i tmavé, běžné i malé | PASS |
| Levý panel editoru, 100 % i 150 %: názvy map, filtr skupin, řádky seznamu (chyby 4 a 5) | PASS |
| Inspektor při 150 %, světlý i tmavý, malé i maximalizované okno (chyba 4) | **FAIL**, viz níže |
| Pravý okraj spodní části inspektoru při 100 % | **FAIL**, nová chyba 8 |
| Pole Preset, tmavý motiv, maximalizované okno, 100 %, po přepínání mezi tématy (chyba 6) | PASS |
| Velikost plovoucí palety, lišty a záložek při 150 % | PASS |
| Změna měřítka za běhu | PASS s omezením: okno si nechá původní DPI a Windows ho zvětší nebo zmenší jako celek. Po 150 % → 100 % je rozložení stejné jako předtím. Po 100 % → 150 % se ověřilo jen to, že DPI zůstalo 96, vzhled NOT RUN. Nové měřítko platí po restartu aplikace |
| Konflikt, volba Ne: načte se verze z disku, soubor se nezmění | PASS |
| Ruční odkaz mezi mapami: cíl se otevře v nové záložce, výchozí mapa zůstane neuložená | PASS |

**Chyba 4, zbývající část: řádky inspektoru se při 150 % překrývají.**
- Postup: nastav měřítko 150 %, spusť aplikaci, otevři mapu, vyber téma a prohlédni si horní část inspektoru.
- Očekávání: každé pole má celý vlastní řádek.
- Skutečnost: výběrové pole je vyšší než jeho řádek. Preset zakrývá horní část pole Rozsah stylu a to zakrývá tlačítka Obnovit dědění a Uložit preset. Tvar zakrývá Výplň, Písmo zakrývá Velikost a pole Čára je dole uříznuté. Popisky a nadpisy jsou celé, ale popisky nejsou zarovnané se svými poli. Stejné překryvy jsou vidět i u polí Zarovnání, Spojnice, Větev, Ikona a Priorita.
- Snímky z cloudu tohle neukázaly. Příčina není ověřená; výšku řádků ovlivňuje `SettleSizes` ve `Workspace.cs`, tam doporučuji začít.

**Chyba 8 (nová): pravý okraj spodní části inspektoru je při 100 % uříznutý.**
- Postup: při 100 % vyber téma a odroluj inspektor dolů.
- Očekávání: všechna tlačítka a texty jsou celé.
- Skutečnost: u obrázku je z tlačítka Odebrat vidět jen „Ode“, u průběhu z textu jen „Nevyp“. Z třetího tlačítka u štítků, vlastních polí, interního odkazu a příloh je vidět jen okraj. Děje se to ve světlém i tmavém motivu; u obrázku i v malém okně, ostatní řádky jsou snímané jen v maximalizovaném.
- Opravy v `2070c6f` rozložení těchto řádků neměnily, první kontrola na Windows chybu nezapsala.

**Oprava obou chyb (`cc8837d`).** Mřížka inspektoru neznala skutečnou výšku výběrových polí, protože tu určují až Windows podle písma a měřítka; teď ji řádku hlásí popisek. Tlačítka měla výchozí šířku 112 px a sama se nezúžila, tři se proto do panelu nevešla; teď mají šířku podle textu a při nedostatku místa se zalomí. Při opravě se navíc našlo, že po otevření nemusel jít inspektor odrolovat až na konec; výška obsahu se teď po každé změně kontroluje. Nový test v `--mastermind-dm` hlídá překryvy, přečnívání i dosah posouvání a uměle zvětší výběrová pole, aby napodobil Windows. Na kódu před opravou selže. Chyba 6 (pole vykreslené jako řádek seznamu) se objevila i u polí grafického objektu; `1e5538b` ji opravuje pro všechna pole inspektoru.

Drobnost: v tmavém motivu má pole Stav světlý rámeček a číselná pole světlé šipky.

**NOT RUN:** přesun okna mezi monitory s různým měřítkem (jen jeden monitor), část inspektoru od řádku Poznámka níž při 150 %, pole Preset po přepínání mezi tématy při 150 %.

Pro další testování: ručně připravené složky `managed` a `managed/maps` musí mít soukromá práva (jen vlastník a SYSTEM, bez dědění), jinak uložení správně skončí hláškou o oprávnění.

Snímky a výpisy tohoto ověření jsou jen na PC v `artifacts/mm-dm`.

#### Výsledky ověření inspektoru na Windows (26. 12. 2026)

Testovaný commit `47b6e64`, stejný počítač a stejné zkušební mapy. Kód se neměnil. Sestavení testů i nové zkušební sestavení proběhlo bez chyb.

| Přepínač | Výsledek |
|---|---|
| `--mastermind-dm` při 100 % | PASS 7/7 |
| `--mastermind-dm` při 150 % | PASS 7/7 |
| `--mastermind` při 100 % | PASS 4/4 |

Ruční kontrola v maximalizovaném okně, pokaždé při 100 % i 150 % a ve světlém i tmavém motivu; pro 150 % se aplikace spustila znovu:

| Kontrola | Výsledek |
|---|---|
| Vybrané téma, celý inspektor až k tlačítkům pod přílohami: pole se nepřekrývají a popisky jsou zarovnané (chyba 4) | PASS |
| Všechna tlačítka a text „Nevyplněno“ jsou celé, při nedostatku místa se zalomí (chyba 8) | PASS |
| Inspektor jde hned po otevření mapy odrolovat až na konec | PASS |
| Vybraný vztah, grafický objekt (ohraničení) a prázdné plátno | PASS |
| Více témat najednou | Pole a tlačítka PASS, text „Smíšené hodnoty…“ **FAIL**, nová chyba 9 |
| Pole Preset po přepínání mezi tématy, 150 %, tmavý motiv (chyba 6) | PASS |

**Chyba 9 (nová, drobná): text „Smíšené hodnoty…“ je dole uříznutý.**
- Postup: otevři mapu s tématy různého vzhledu, klikni na plátno, stiskni Ctrl+A a podívej se v inspektoru pod tlačítko Vložit styl.
- Očekávání: oba řádky textu jsou celé.
- Skutečnost: druhému řádku „úprava změní jen zvolenou vlastnost.“ chybí spodní část písmen p a j. Děje se to při 100 % i 150 % a v obou motivech. Text jde přečíst.
- Jde o popisek `mixedStyleHint` ve `Workspace.Inspector.cs`. Dřívější kontroly na Windows výběr více témat neprohlížely, takže není jasné, odkdy chyba existuje.

**Oprava chyby 9 (26. 12. 2026, na PC na výslovnou žádost uživatele).** Panel oddílu se popisku ptal na výšku bez omezení šířky, dostal výšku jednoho řádku a po zalomení textu uřízl konec oddílu. Nový `WrapLabel` hlásí výšku pro skutečnou šířku panelu, stejně jako `WrapRow` u tlačítek. Stejnou vadu měly i popisky s údaji o listu, s cílem interního odkazu a s upozorněním u rozložení větve, když se jejich text zalomil; používají teď stejný prvek. Test `--mastermind-dm` nově kontroluje smíšený výběr i dlouhé texty v těchto popiscích; bez opravy selže (ověřeno u smíšeného výběru a interního odkazu).

| Přepínač po opravě, Windows při 100 % | Výsledek |
|---|---|
| `--mastermind-dm` | PASS 7/7 |
| `--mastermind` | PASS 4/4 |
| `--mastermind-gs` | PASS 5/5 |
| `--mastermind-nc` | PASS 6/6 |

`--mastermind-backup` se neopakoval, oprava se týká jen výšky popisků.

Ruční kontrola nového zkušebního sestavení z `0d9393b`, maximalizované okno, při 100 % i 150 % a ve světlém i tmavém motivu:

| Kontrola | Výsledek |
|---|---|
| Text „Smíšené hodnoty…“ při výběru více témat | PASS, oba řádky celé |
| Údaje o listu s dlouhým názvem (tři řádky) | PASS |
| Upozornění u rozložení větve na časové ose (dva řádky) | PASS |
| Dlouhý cíl interního odkazu (tři řádky) | PASS |
| Test `--mastermind-dm` s touto opravou, 100 % i 150 % | PASS 7/7 |

**Posouvání inspektoru, opakovaná zkouška.** Při první kontrole se inspektor jednou zastavil uprostřed. Zkouška se proto zopakovala při 150 %, v tmavém motivu a na časové ose, vždy hned po úpravě mapy. Poloha posuvníku se četla přímo z Windows.

| Kontrola | Výsledek |
|---|---|
| Kolečko, myš na levém okraji inspektoru, 15 kol | PASS, vždy až na konec; jednou s krátkou pauzou |
| Tažení posuvníku dolů a zpět nahoru, 10 kol | PASS, vždy až na konec a zpět; ve čtyřech kolech s krátkou pauzou |
| Kolečko, myš nad poli, 3 kola | **FAIL** ve všech, nová chyba 10 |

**Krátká pauza při posouvání (pozorování, není to trvalé zaseknutí).**
- Postup: změň strukturu mapy a hned posouvej inspektor.
- Skutečnost: aplikace občas asi 0,2 až 0,7 s nereaguje. V zachyceném kole se inspektor posunul o 120 místo 840 bodů a zbytek dojel sám, bez dalšího otočení kolečka.
- Příčina: nejspíš zápis zotavovací kopie, který běží v hlavním vlákně okna. V měřeném případě začala pauza ve stejnou chvíli, kdy vznikl `recovery.mmind`. Většina zápisů znatelnou pauzu nezpůsobí a proč některé trvají déle, se nezjišťovalo.
- Stejná pauza nejspíš vysvětluje i původní zastavení: skript tehdy skončil, když se inspektor mezi dvěma snímky nepohnul. Zpětně to potvrdit nejde.

**Chyba 10 (nová): kolečko přestane posouvat inspektor nad Poznámkou a nad seznamy.**
- Postup: vyber téma, najeď myší nad pole v inspektoru a otáčej kolečkem dolů.
- Očekávání: inspektor dojede až k tlačítkům pod přílohami.
- Skutečnost: jakmile se pod kurzor dostane pole Poznámka, posouvání se zastaví, i když je pole prázdné. Další otáčení kolečkem nepomůže. Pomůže přesunout myš mimo pole nebo táhnout posuvník.
- Při 150 % v tmavém motivu totéž dělají prázdné seznamy štítků, vlastních polí a příloh. Při 100 % ve světlém motivu se to potvrdilo u Poznámky a jednoho seznamu.
- `PanelScroll` nechává víceřádkovým polím a seznamům vlastní kolečko záměrně, i když v nich není co posouvat. `PanelScroll.cs` ani `RichNoteEditor.cs` se proti `main` nezměnily, chyba tedy nejspíš není nová v 0.7.0; ve verzi 0.6.2 se nezkoušela.
- `PanelScroll` je společný pro více modulů. Oprava v něm vyžaduje souhlas, oprava jen v inspektoru Mastermindu ne.

**Oprava chyby 10 (`662fdc8`, jen v Mastermindu).** Poznámka, seznamy, číselná a textová pole v inspektoru předají kolečko inspektoru, jakmile samy nemají v daném směru co posouvat. Dlouhý seznam nebo poznámka se tedy nejdřív posunou samy. Sdílený `PanelScroll` se nemění. Nový test v `--mastermind-dm` pošle kolečko každému takovému poli; na kódu před opravou se inspektor nad žádným z nich nepohnul. V cloudu prošly `--mastermind-dm` 7/7 při 100 % i 150 %, `--mastermind` 4/4, `-gs` 5/5 a `-nc` 5/6 (chybí jen archivovaná DLL).

**Doplnění pro dlouhou poznámku (26. 12. 2026, na PC se souhlasem uživatele).** S `662fdc8` kolečko na Windows dál uvázlo nad poznámkou delší než její pole: na konci textu se inspektor nepohnul ani po 40 otočeních. Windows hlásí konec posunu poznámky o bod jinak než u seznamu. Cestou nahoru se navíc poznámka zastaví kousek pod začátkem, protože jezdí po celých řádcích. `PassWheel` teď počítá obojí. Zbytek kratší než řádek dorovná na kraj a kolečko předá inspektoru. Test `--mastermind-dm` nově projde dlouhou poznámku dolů i nahoru; na `662fdc8` selže.

| Přepínač po doplnění, Windows při 100 % | Výsledek |
|---|---|
| `--mastermind-dm` | PASS 7/7 |
| `--mastermind` | PASS 4/4 |
| `--mastermind-gs` | PASS 5/5 |
| `--mastermind-nc` | PASS 6/6 |

`--mastermind-backup` se neopakoval, oprava se dat netýká.

Ověření `9d277ff` myší v běžící zkušební aplikaci, 100 % ve světlém motivu a 150 % v tmavém:

| Kontrola | Výsledek |
|---|---|
| Kolečko s myší nad poli shora až na konec inspektoru, 3 kola při každém měřítku | PASS, jednou s už popsanou krátkou pauzou |
| Prázdná Poznámka a prázdný seznam předají kolečko inspektoru | PASS |
| Dlouhá poznámka a pět štítků: nejdřív se posunou samy, na kraji předají kolečko, dolů i nahoru | PASS |
| `--mastermind-dm` při 150 % | PASS 7/7 |

**Chyba 11 (nová, závažná): kurzor v Poznámce při psaní skočí na začátek a text se zpřehází.**
- Postup: vyber téma, klikni v inspektoru do pole Poznámka a piš souvisle déle než 5 sekund.
- Očekávání: text přibývá tam, kde je kurzor.
- Skutečnost: po automatickém uložení zotavovací kopie, 5 sekund po první změně, je kurzor na začátku. Další text se vloží před už napsaný. V aplikaci tak poznámka psaná od „r1“ začínala při 150 % textem „17“ a při 100 % textem „r19“. Dočasný test to potvrdil: „prvni “, uložení kopie a „druhy“ dá „druhyprvni “.
- Příčina: `WriteDraft` uloží rozepsanou poznámku do mapy, inspektor se obnoví a `RichNoteEditor.LoadNote` text načte znovu s kurzorem na začátku.
- Stejné volání je i v `main`, chyba tedy nejspíš existuje i ve vydané verzi 0.6.2; tam se nezkoušela.

**Vzhled, drobné:** posuvník plné Poznámky a seznamu štítků byl v tmavém motivu bílý.

**Oprava chyby 11 a posuvníků (26. 12. 2026, na PC na výslovnou žádost uživatele).** Obnova inspektoru u téhož tématu nechá poznámku být, pokud v poli už je stejný text jako v mapě. Jiné téma nebo změna zvenčí, například Zpět, text dál načte znovu. Stejně se chová pole Odkaz: mezera napsaná těsně před uložením kopie nezmizí a kurzor neskočí. Posuvníky Poznámky, štítků, vlastních polí a příloh se řídí motivem. Sdílené části se neměnily.

Nový test „MM-DM-06 psaní v inspektoru při ukládání kopie“ píše do poznámky i odkazu přes uložení kopie, včetně kurzoru uprostřed textu, formátování, změny tématu a Zpět. Bez opravy selže.

| Přepínač po opravě chyby 11, Windows při 100 % | Výsledek |
|---|---|
| `--mastermind-dm` | PASS 8/8 |
| `--mastermind` | PASS 4/4 |
| `--mastermind-gs` | PASS 5/5 |
| `--mastermind-nc` | PASS 6/6 |

Posuvníky Poznámky, štítků a vlastních polí: PASS na snímcích obrazovky ve světlém i tmavém motivu při 100 %. 
Ověření `52bb5fd` klávesnicí v běžící zkušební aplikaci, 100 % ve světlém motivu a 150 % v tmavém:

| Kontrola | Výsledek |
|---|---|
| Souvislé psaní 12 řádků po dobu 16 s, během něj dvě uložení zotavovací kopie | PASS, text přesně odpovídá |
| Kurzor na konci prvního řádku: psaní, uložení kopie, další psaní | PASS |
| Odkaz `C:\Moje mapy` s uložením kopie hned po mezeře | PASS |
| Poznámka i odkaz po přepnutí na jiné téma a zpět | PASS |
| Posuvník Poznámky v tmavém motivu při 150 % | PASS |

NOT RUN: posuvník plného seznamu příloh, seznamy štítků a polí při 150 % a `--mastermind-dm` s touto opravou při 150 %.

**Posouzení krátké pauzy:** vydání nebrání. Zotavovací kopie se zapisuje v hlavním vlákně i s čekáním na disk stejně jako v 0.6.2 a 0.7.0 píše jen mapy, které se od poslední kopie změnily. Zápis na pozadí by měnil pořadí ukládání a ochranu dat, proto patří do samostatné etapy; při vydání se zapíše do ROADMAP.

Snímek `editor-v-okne` z testu `--mastermind-dm` je na Windows neúplný: chybí levý panel, plátno a část inspektoru. V běžící aplikaci se to neprojevilo, nejspíš jde jen o způsob pořízení snímku.

**NOT RUN:** malé okno a jiná šířka inspektoru, souhrn a komentář (z grafických objektů se kontrolovalo jen ohraničení), přesun okna mezi monitory s různým měřítkem (jen jeden monitor).

Snímky a výpisy jsou jen na PC v `artifacts/mm-dm` (`shots2` až `shots5`, `logs2`, `logs3`).

### Jak to funguje

- **Zotavovací kopie:** první mapa používá `recovery.mmind` jako 0.6.2, další `recovery-2.mmind` atd. Po pádu se Mastermind ptá na každou zvlášť.
- **Katalog:** má schéma 2 a mapy ukládá pod novým klíčem. Verze 0.6.2 takový katalog odmítne, místo aby při zápisu zahodila skupiny a koš. Návrat na 0.6.2 proto znamená vrátit i původní katalog.
- **Kopie původního katalogu:** před prvním zápisem se uloží do složky `library-before-0.7.0` v datech modulu, a to i poškozený katalog.
- **Backup V2:** verze dat zůstává 1, takže se automatické zálohy nezastaví. Zálohy s katalogem z 0.6.0 a 0.6.2 se obnoví a převedou.
- **Přejmenování** mění jen název v knihovně, soubor ne. Obnova při shodě názvu přidá číslo.
- **Koš:** trvalé smazání jde jen ručně z koše a jen uvnitř spravované složky.
- **Soubory bez položky** po dřívějším „Odebrat z knihovny“ se nemažou; vrátí je nabídka Přidat v okně Knihovna map.

### Známá omezení

- Volba seznam/dlaždice se pamatuje jen do zavření aplikace.
- Limit 63 spravovaných map zahrnuje archiv i koš.
- Hledání vynechává koš a obsah příloh a ukáže nejvýš 200 nálezů.
- Nedostupná síťová cesta se po 4 sekundách přeskočí. Skutečný NAS NOT RUN.
- Zápis zotavovací kopie může aplikaci na okamžik zdržet (na Windows naměřeno 0,2 až 0,7 s), stejně jako v 0.6.2.
- Při osmi mapách v úzkém okně jsou názvy neaktivních záložek zkrácené; celou cestu ukáže popisek.

### Závěrečná kontrola před vydáním

Ostrý profil, skutečné mapy ani `artifacts/current` nepoužívej. Kód neměň.

1. Sestav testy, `--mastermind-dm` spusť i při 150 %, a připrav nové zkušební sestavení (`-p:MastermindCandidate=true` do `artifacts/candidates/mastermind/app`).
2. Chyba 10 při 150 % v tmavém motivu a krátce při 100 % ve světlém: kolečko s myší nad poli dojede v inspektoru shora až k tlačítkům pod přílohami. Seznam štítků s více položkami, než se vejde, a dlouhá poznámka se nejdřív posunou samy a na svém konci předají kolečko inspektoru, dolů i nahoru.
3. Kompletní regrese jednou, ve stejném rozsahu a stejným způsobem jako u Scribe ([plán Scribe](SCRIBE_0_1_0_PLAN.md), „Kompletní regrese“), a k tomu všechny přepínače `--mastermind*` z tabulek výše, `--plat-sb1` a `--plat-sb3`. Testy citlivé na souběh spouštěj samostatně.
4. Selhání porovnej se seznamem známých selhání u Scribe. Na `main` ověř jen ta, která v něm nejsou. Zapiš, co selhává jen na této větvi.

### Výsledky plné regrese

Provedeno 26. 12. 2026 na Windows při 100 % na `7c9f91d` (sestavení Release bez chyb). Větev mění ve `src` jen `src/Modules/Mastermind`. **Žádné selhání se nepotvrdilo jen na této větvi.**

| Oblast | Výsledek |
|---|---|
| `--mastermind-dm` 8/8, `--mastermind` 4/4, `-model` 1/1, `-gs` 5/5, `-nc` 6/6, `-ds` 6/6, `-gs-rf` 4/4, `-gs-storage` 1/1, `-backup` 1/1 | PASS |
| `--plat-sb1` 18/18, `--plat-sb3` 7/7 | PASS |
| Restore 51/51, Archivist 228/228, Profiles 14/14, Backup.Compatibility, ImageBatch, ImageDownloading, ImageProcessing, ArchiveProcessing, XmlProcessing a 16 sad XmlFeeds | PASS |
| Backup 34/34, PdfProcessing 20/20, Xml-check | PASS až při samostatném opakování; napoprvé selhaly při souběhu a nedostatku paměti |
| Výchozí sada 81/81, Kalendář, Memoir, Scribe, Singularity, Prism, Pathfinder, nastavení, ovládací prvky, dialogy a motiv Rozcestníku, ikony, branding | PASS |
| `--settings-integration` 15/15, `--radimnexus` 51/51, `--rozcestnik-cards` 1/1 | PASS při samostatném spuštění; první a poslední napoprvé neprošly (vypršené časy, obsazená schránka) |
| `--shell-ui` 10/3, `--review-ui` 5/1, `--settings-imageconverter` 32/2, `--image-redesign` 17/1, `--image-batch-retry` 0/5, `--ui` samostatně 92/5 (PASS/FAIL) | FAIL, všechna selhání jsou známá z `main` |
| `--image-workspace` 22/6, `--image-batch-ui` 19/7, `--archivist` 86/15 (po jednotlivých testech) | FAIL, známá z `main` kromě tří níže |

Tři selhání navíc při samostatném opakování prošla: „D1: physical hardlink and case duplicate removal“, „D2c selected path survives sorting“ (3×) a „HER-DETAIL: every state of the detail fits…“ (78 s; napoprvé překročil limit 150 s při souběhu).

Při souběhu skončila `--ui` dvakrát předčasně, jednou s hláškou „Registrace DragDrop se nezdařila“. Samostatně doběhla a hláška se neobjevila. Příčina není zjištěná.

NOT RUN: `--mastermind-dm` při 150 % s opravou chyby 11 (vynecháno podle rozhodnutí uživatele; psaní a posuvník Poznámky při 150 % jsou ověřené v běžící aplikaci), `--mastermind-clipboard`, sady nad velkými daty, měření výkonu a sady nad vydaným sestavením.

### Ověření oprav na Windows

Provedeno 26. 12. 2026 na `47b6e64`, výsledky jsou v oddílu „Výsledky ověření inspektoru na Windows“. Postup pro inspektor (chyby 4 a 8): Ostrý profil, skutečné mapy ani `artifacts/current` nepoužívej. Kód neměň; když něco selže, zapiš postup, očekávání a skutečnost.

1. Sestav testy (Release, win-x64) a spusť `--mastermind-dm --screenshots <složka>` při měřítku 100 % a znovu při 150 %, potom jednou `--mastermind <složka>`. Všechny mají projít celé.
2. Sestav znovu `RadimHub.Shell` s `-p:MastermindCandidate=true` do `artifacts/candidates/mastermind/app`. Po změně měřítka aplikaci spusť znovu.
3. Při 100 % i 150 %, ve světlém i tmavém motivu, projdi celý inspektor shora až k tlačítkům pod přílohami:
   - Žádné pole nezakrývá sousední řádek a popisky jsou zarovnané se svými poli.
   - Všechna tlačítka a text „Nevyplněno“ jsou celé; na užším místě se smí zalomit na další řádek.
   - Inspektor jde hned po otevření mapy odrolovat až na konec.
4. Totéž krátce pro vybraný vztah, grafický objekt, více témat najednou a prázdné plátno.
5. Pole Preset po přepínání mezi tématy při 150 % v tmavém motivu.

### Původní úplná kontrola na Windows (provedená před opravami)

Ostrý profil ani skutečné mapy nepoužívej.

1. Sestav projekt testů v Release pro win-x64 a spusť každý přepínač samostatně: `--mastermind-dm --screenshots <složka>`, `--mastermind-gs-storage`, `--mastermind-backup <složka>`, `--mastermind <složka>`, `--mastermind-gs`, `--mastermind-nc`, `--mastermind-gs-rf`, `--mastermind-ds`, `--mastermind-model`, `--plat-sb1`, `--plat-sb3`. Když něco selže, ověř příčinu podle diffu; u F04 a řádků 677 a 736 stačí zjistit, zda na Windows projdou.
2. Sestav `RadimHub.Shell` s `-p:MastermindCandidate=true` do `artifacts/candidates/mastermind/app` a spusť ho. Data musí vzniknout ve vedlejší složce `data`.
3. V něm ručně:
   - Otevři tři mapy, v každé něco změň a přepínej přes Ctrl+PageUp a Ctrl+PageDown. Ctrl+S uloží jen aktivní, Ctrl+F4 ji zavře.
   - Neulož dvě mapy, počkej 10 sekund, ukonči proces ve Správci úloh a spusť znovu. Mají se nabídnout obě kopie.
   - Změň otevřený soubor jiným programem a ulož. Má se nabídnout řešení konfliktu.
   - V okně Knihovna map vyzkoušej skupiny, štítky, dlaždice, hledání v obsahu, archiv, koš, obnovu a odkaz na soubor mimo spravovanou složku.
   - Udělej zálohu a obnov ji ve druhém zkušebním profilu.
4. Zkontroluj vzhled ve světlém a tmavém motivu, v malém a maximalizovaném okně, při 100 % a 150 %, včetně znaků ★ a ▾, které písmo v cloudu neumělo zobrazit.

### Převzetí v cloudu a zadání review

Změny agenta z PC (`9d277ff`, `52bb5fd`) cloudové vlákno přečetlo bez nálezu, sdílený kód nemění. `--mastermind-dm` s opravou chyby 11 pod Wine: PASS 8/8 při 100 % i 150 %. Kód načítání poznámky a zotavovací kopie, který chybu 11 způsoboval, je v `main` (0.6.2) stejný; na běžící 0.6.2 se nezkoušela.

Pokud Radim zvolí nezávislé review, provede se jednou, v nové konverzaci a jen čtením kódu:

- Rozsah: `git diff origin/main...HEAD -- src/Modules/Mastermind`.
- Hlavní otázka: může uživatel přijít o mapu nebo její obsah? Ukládání a konflikty, zotavovací kopie více map, převod knihovny, archiv, koš a trvalé smazání, kopie a externí odkazy, zavření tabu a aplikace, Backup V2 a obnova.
- Hlásí se jen kritické a závažné vady s konkrétním postupem, jak nastanou. Ostatní nápady patří do backlogu.
- Plná regrese se neopakuje.

### Vydání 0.7.0 (26. 12. 2026)

Radim schválil sloučení a vydání po plné regresi. Nezávislé review neproběhlo.

- **Verze:** Mastermind 0.6.2 → 0.7.0. Shell 1.1.0 a ostatní komponenty beze změny.
- **Plná regrese** se neopakovala, vydání mění jen číslo verze, historii změn a dokumenty.
- **Cílené testy vydané verze na Windows při 100 %:** `--mastermind-dm` PASS 8/8, `--settings-modernization` PASS 9/9 včetně přibalené historie změn.
- **`artifacts/current`** odpovídá sestavení z `main` `b37a920` ve všech souborech. Vydaná aplikace se s ostrým profilem nespouštěla: NOT RUN.
- **První spuštění** převede katalog knihovny a jeho původní podobu uloží do `library-before-0.7.0`. Návrat na 0.6.2 znamená vrátit i tento katalog.

### Oprava po vydání: prázdné nabídky Mapa a Motiv (26. 12. 2026)

Hlášení Radima z vydané 0.7.0: nabídky Mapa a Motiv na liště editoru jsou prázdné, vidět je jen úzký proužek.

- **Příčina:** nabídka se roztáhne podle svého obsahu, ale dokovaná galerie svou šířku nehlásí. Zbyly jen okraje, 20 px. Stejná chyba je i ve vydané 0.6.2 (ověřeno stejným testem na `2094545`), regrese ji neodhalila, protože nabídky lišty žádný test neotvíral.
- **Oprava, jen v `Galleries.cs`:** obě galerie v nabídce mají určenou šířku a rozměry podle měřítka obrazovky, posuvník motivů se řídí motivem aplikace.
- **Ostatní nabídky lišty** (Soubor, Objekty, režim zobrazení) chybu nemají.
- **Test** „MM-DM-07 nabídky nástrojové lišty“ otevře všech pět nabídek ve světlém i tmavém motivu, zkontroluje, že je vidět celý obsah, vybere strukturu i motiv a projde galerii s 12 vlastními motivy. Bez opravy selže.
- **Do opravy:** struktura i motiv se dají změnit v pravém panelu Vlastnosti, když není vybrané žádné téma (klepnutí do prázdného místa plátna).

| Přepínač s opravou, cloud pod Wine | Výsledek |
|---|---|
| `--mastermind-dm` při 100 % i 150 % | PASS 9/9 |
| `--mastermind` | PASS 4/4 |
| `--mastermind-gs` | PASS 5/5 |
| `--mastermind-nc` | 5/6, chybí jen archivovaná DLL jako dříve |

Kontrola na Windows 26. 12. 2026 na `3921336` při 100 %. Sloučení a vydání jako 0.7.1 schválil Radim, plná regrese se podle jeho rozhodnutí nespouštěla.

| Kontrola na Windows | Výsledek |
|---|---|
| `--mastermind-dm`, včetně MM-DM-07 | PASS 9/9 |
| `--mastermind` | PASS 4/4 |
| `--mastermind-gs` | PASS 5/5 |
| Zkušební aplikace, nabídka Mapa ve světlém i tmavém motivu | PASS, všech 7 struktur je vidět celých |
| Zkušební aplikace, nabídka Motiv ve světlém i tmavém motivu | PASS, všech 8 motivů i tlačítko pro uložení je vidět celých |
| Nabídky při 150 % na Windows | NOT RUN; v cloudu PASS |
| Vydaná verze: MM-DM-07 a `--settings-modernization` | PASS 1/1 a 9/9 |
| Vydání Mastermind 0.7.1, `main` a `artifacts/current` | HOTOVO 26. 12. 2026 (`ede8e4d`), soubory se shodují se sestavením |
| Spuštění vydané aplikace s ostrým profilem | NOT RUN |

### Oprava pomalého otevření (26. 12. 2026)

Radim hlásil pomalý start Mastermindu a schválil opravu na větvi `feature/mastermind-start`, potom i sloučení a vydání jako 0.7.2. Plná regrese není součástí.

- **Příčina:** při skládání okna každý přidaný prvek a každá změna poměru panelů znovu rozmístily celý inspektor. Oprava oříznutých textů při 150 % v 0.7.0 přidala úpravu šířky tlačítek po jednom (`SettleSizes`), sama trvala asi 2,4 s. Počet map ani překlad kódu za běhu na čas podstatný vliv nemají.
- **Oprava, jen v Mastermindu:** `LayoutHold` pozastaví rozmístění po dobu skládání okna a potom ho provede jednou zevnitř ven. `ApplyPanelLayout` mění poměry panelů najednou.

| Kontrola na Windows | Výsledek |
|---|---|
| Otevření modulu s prázdnou knihovnou, 100 %, 3 střídavá spuštění | 0.7.1: 7,8 až 8,9 s; s opravou 3,3 až 4,3 s |
| Totéž při 150 %, 2 spuštění | 0.7.1: 7,8 a 8,5 s; s opravou 3,2 a 3,6 s |
| Poloha všech viditelných prvků proti 0.7.1, 100 % i 150 %, vybrané téma i prázdné plátno | PASS, beze změny |
| Snímky obrazovky celého modulu proti 0.7.1, tmavý motiv, inspektor nahoře, uprostřed a na konci, 100 % i 150 % | PASS, 12 dvojic shodných do bodu |
| `--mastermind-dm` 9/9, `--mastermind` 4/4, `-gs` 5/5, `-nc` 6/6, `-ds` 6/6, `-gs-rf` 4/4, `--plat-sb3` 7/7, při 100 % | PASS |
| `--mastermind-dm` při 150 %: dialog knihovny, MM-DM-06 a MM-DM-07 | PASS 3/3 |
| Vydaná verze při 100 %: MM-DM-06, MM-DM-07 a `--settings-modernization` | PASS 2/2 a 9/9 |
| Vydání Mastermind 0.7.2, `main` a `artifacts/current` | HOTOVO 26. 12. 2026 (`b46709d`), soubory se shodují se sestavením |

Časy jsou z malého měřicího programu nad knihovnami aplikace, ne z celého RadimHubu. NOT RUN: měření v celé aplikaci a s ostrým profilem, porovnání snímků ve světlém motivu. Automatický test rychlosti nepřibyl, časový limit by při zatíženém počítači selhával.

**Další krok:** žádný povinný. Mastermind 0.8.0 a převzetí katalogu ikon (IK-C) vyžadují samostatný souhlas.
