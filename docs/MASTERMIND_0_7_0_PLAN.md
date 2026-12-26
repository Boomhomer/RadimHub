# Mastermind 0.7.0 — Document Management (MM-DM)

**Projekt:** Boomhomer/RadimHub · RadimHub.Mastermind  
**Stav:** detailní implementační plán vycházející ze schválené produktové roadmapy; rozsah, testy a akceptace schváleny 25. 12. 2026 ([oddíl 0](#0-schválené-zadání-25-12-2026)); implementace nezahájena.  
**Základ:** vydaný Mastermind 0.6.2; skutečný SHA a verze komponent ověřit při zahájení.  
**Navržená větev:** `feature/mastermind-document-management` (schválena; pouze ve stávajícím pracovním kořeni).  
**Zdroj:** [ROADMAP.md – Mastermind](ROADMAP.md#mastermind--produktový-plán-po-rh-081-schváleno-17-12-2026), [RH-065, zejména §6](MASTERMIND_RH065.md), [0.6.0 Graphics & Styles](MASTERMIND_0_6_0_PLAN.md), [MM-NC 0.5.0](MASTERMIND_NODE_CONTENT.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Cílem je funkční kandidát, nikoli pouze mockup. Kontrakty 0.6.0 přečíst ze skutečného výsledku, nepředpokládat dosud nerealizované schéma.

## 0. Schválené zadání (25. 12. 2026)

Rozsah, testy a akceptaci schválil Radim 25. 12. 2026. Kde se oddíly 1 až 9 liší, platí tento oddíl. Technická zjištění vycházejí z `main` `4d0aa1a` (Mastermind 0.6.2, `.mmind` v6); pokud se kód změnil, před zahájením je ověř.

**Kde se programuje (změna 26. 12. 2026):** Mastermind 0.7.0 dokončí cloudové vlákno projektu RadimHUB na větvi `claude/project-thread-p1hsv5`, kde je i průběžný „Stav předání“. Agent na PC mezitím pracuje na Memoiru 0.2.0 a po dokončení spustí připravené kontroly na Windows. Průběžné commity, push na tuto větev a otevření pull requestu jsou schváleny; sloučení a vydání se schvalují zvlášť. Platí pravidla v [AGENTS.md](../AGENTS.md), sekce Střídání agentů. Zkušební sestavení používá oddělená data (`-p:MastermindCandidate=true`).

Testy `PlatformSbTests` a `PlatformSb3Tests` hledají v Mastermindu přes reflexi jména `workspace`, `Document` a `Apply`; při přejmenování je uprav a spusť.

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

- [ ] Tři mapy (dvě uložené, jedna nová) fungují nezávisle a Ctrl+S uloží jen aktivní.
- [ ] Po simulovaném pádu se obnoví dvě neuložené mapy a SHA-256 originálů se nezmění.
- [ ] Konflikt revize, selhání zápisu a zrušení zavření nezpůsobí ztrátu dat.
- [ ] Knihovna z 0.6.2 se převede beze ztrát v obou podobách katalogu.
- [ ] Fungují dvě úrovně skupin, štítky, dlaždice a hledání, které otevře uzel v jiné mapě.
- [ ] Archiv, koš i obnova při shodě názvů nezmění obsah map; odebrání externího odkazu nesmaže soubor.
- [ ] Záloha a obnova do druhého profilu projde na Windows a mapy z koše se neobjeví mezi aktivními.
- [ ] Vizuální kontrola je hotová a plán obsahuje „Stav předání“ s výsledky PASS / FAIL / NOT RUN.

### Oprávnění

Schváleny jsou průběžné commity a push na pracovní větev a otevření pull requestu. Sloučení do `main`, zvýšení verze, CHANGELOG a vydání schvaluje Radim zvlášť. Při nutné změně rozsahu nebo riziku ztráty dat se zastav a zeptej se.

## 1. Uživatelský scénář a cíl

Radim pracuje na několika mapách zároveň, potřebuje přejít z architektury aplikace do roadmapy pomocí dokumentového tabu, najít mapu podle obsahu, uspořádat vlastní knihovnu a otevřít externí .mmind bez vytváření kopie. Hotový projekt archivuje, z koše případně obnoví špatně odebranou vlastní mapu. Při zavření nebo pádu neztratí změny ani jednu z otevřených map.

**Nutné:** více otevřených map, bezpečné relace a zotavení, podskupiny, štítky dokumentů, seznam/dlaždice s miniaturami, hledání napříč knihovnou, archiv a koš, evidence externích map, volitelná uživatelem iniciovaná asociace .mmind ve Windows.
**Užitečné, ale volitelné ke schválení:** zálohování `workspace.json` v Backup V2 s volbou obnovy bez preferencí; přesná pravidla perzistence stavu tabů.  
**Mimo rozsah:** automatická obnova všech otevřených map po restartu jako povinnost, automatické mazání koše, cloud, sdílení map, paralelní editace mezi uživateli, synchronizace NAS, redesign Shellu, nové importní/exportní formáty 0.8.0. Nový typ dokumentu nebo vyšší limity velikosti/knihovny nejsou součástí bez schválení.

## 2. Výchozí technické zjištění (0.5.0, aktualizovat v A)

- [Workspace.cs](../src/Modules/Mastermind/Workspace.cs) drží jednu `History`, výběr, `Viewport`, geometrii a společné ovládací prvky; [Workspace.Files.cs](../src/Modules/Mastermind/Workspace.Files.cs) má jediný `source`, `draft`, timer 5000 ms, zotavovací cestu a Save/Confirm/PrepareClose/TryFreeze/Thaw.
- [Workspace.Documents.cs](../src/Modules/Mastermind/Workspace.Documents.cs) naviguje uvnitř dokumentu a přes odkazy; ty nesmí při přechodu mezi mapami zahodit jiné relace.
- [Library.cs](../src/Modules/Mastermind/Library.cs): `LibraryEntry(Path, Group, Favorite, Opened)`, vyhledávání podle názvu, atomický zápis katalogu, validace unikátních cest. [ManagedMaps.cs](../src/Modules/Mastermind/ManagedMaps.cs): spravovaná složka `managed/maps`, limit 63 map; externí plná cesta odlišena od relativního jména spravované mapy.
- [MapFile.cs](../src/Modules/Mastermind/MapFile.cs) validuje aktuální .mmind v5, limit 16 MiB, revize zdroje prostřednictvím SHA-256, ochrana před přepsáním konfliktu. [MastermindTransfer.cs](../src/Modules/Mastermind/MastermindTransfer.cs) používá `mastermind.maps`, validuje členy a reference při záloze i selektivní obnově.
- [WorkspaceLayout.cs](../src/Modules/Mastermind/WorkspaceLayout.cs): `workspace.json` schéma 1, mimo spravovaný adresář a mimo Backup V2; chrání soubor nezávislou revizí. Ověřit jeho stav po 0.6.0.
- Skutečné požadavky Shellu na aktivaci modulu, jedinou instanci, startovní argumenty, závěr životního cyklu a zmrazení prověřit v A.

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
- Ctrl+S ukládá pouze aktivní mapu; Ctrl+Tab přepíná dokumenty, Ctrl+W zavírá aktivní dokument, pokud to nekoliduje s etablovanými Shell zkratkami (vyřešit v A); zkratky nekradou fokus editoru poznámek či textových polí. Nabídnout přístupné ovládání myší i klávesnicí.
- Interní odkaz na jiný dokument jej otevře/aktivuje a přejde na stabilní ID listu a uzlu. Při nedostupném cíli nezavře výchozí mapu ani nenahradí její editor.
- Přiměřený počet otevřených relací stanovit v A na základě skutečného scénáře, nikoli neomezené držení map v paměti. Při limitu žádné automatické zavírání dirty dokumentů.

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
- Hledání napříč knihovnou: metadata a text v dostupných mapách (název, list, text uzlu, podtitulek, štítky, textový stav, poznámky a textová vlastní pole). Nevytěžovat obsah binárních příloh ani nespouštět soubory. V A zvolit jednoduchý index/cache odvozený od revizí, nikoliv nový databázový engine. Výsledky nesou ID mapy/listu/uzlu, kliknutí otevře správnou relaci a naviguje, při zastaralém výsledku bezpečně aktualizuje.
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
- Zahrnutí koše do zálohy: navržený jednoduchý výchozí režim zálohuje veškeré platné spravované mapy včetně archivu/koše a metadata stavu; koš se po obnově neobjeví jako aktivní. Externí reference zůstávají metadata; jejich originál není automaticky součástí backupu. Zahrnutí a zálohovou politiku potvrdit v A, neplést s celkovou zálohou Shellu jiných dat.

**Akceptace:** přidat spravovanou kopii i externí odkaz, archivovat/vrátit, přesunout do koše, obnovit při kolizi, ověřit zachování originálních SHA-256 a členství. Chybná akce nad externím odkazem neodstraní fyzický soubor.

## 7. MM-DM-05 — Windows asociace a Backup V2

### Asociace .mmind

- Volitelná uživatelem iniciovaná registrace v uživatelském kontextu bez administrátorských práv, pokud Windows umožní; respektovat aktuální výchozí aplikaci a systémový výběr uživatele. Nepřepisovat chráněnou UserChoice ani cizí asociace. Přidat srozumitelnou akci nastavit/odstranit pouze vlastní registraci a vlastní dokumentovou ikonu.
- Portable režim musí fungovat bez zápisu registru. Před registrací prověřit stávající podporované cesty a spustitelný soubor; nespojovat asociaci s dočasným kandidátem. Registry a spuštění testovat nejprve fake adapterem / izolovaným explicitně povoleným scénářem, skutečnou registraci pouze po souhlasu.
- Otevření z Průzkumníku předá jednu validovanou cestu bezpečně již běžícímu Shellu, aktivuje Mastermind/relevantní tab, případně při startu otevře modul po inicializaci profilu. Ověřit quoting, mezery, více argumentů, chybějící či poškozený dokument a nebezpečné cesty. Neinterpretovat předanou cestu jako příkaz ani nepouštět další proces pro payload.
- Pokud stávající Shell neumí předat dokument, navrhnout minimální cílený integrační bod. Případná změna sdíleného lifecycle/IPC vyžaduje doloženou potřebu a výslovný souhlas, nikoli redesign.

### Záloha/obnova

- Aktualizovat modulový `MastermindTransfer` podle skutečného formátu knihovny 0.6.0 a nových metadat skupin/archivu/koše. Zůstat u stávajícího Backup V2, zachovat ochrany validace a selektivní obnovy. Pro knihovnu s referencemi nepovolovat kandidát s chybějícím povinným spravovaným členem.
- Šablony, palety, vlastní ikony a přílohy z 0.6.0 nesmí v důsledku změny knihovny zmizet. Externí odkazy bez místních binárních dat se obnovují jako odkazy; cílový profil musí jasně rozlišovat jejich dostupnost. Uživatelův skutečný externí soubor se bez povolení nemění.
- Volitelně zálohovat `workspace.json` jako oddělenou preferenci, ne jako podmínku obnovy map. Pokud uživatel schválí: použít existující verzovanou DocumentFile a modulový backup/restore adaptér, číst zálohu bez této preference, validovat schema, nedotknout se lokální preference pokud není obnovována, zmrazit zápisy a korektně obnovit stav. Jinak zůstane preference lokální.
- Formát map zbytečně nezvyšovat, pokud změněna jen knihovna či relace. Verze knihovny/recovery se řídí jejich samostatnými kontrakty; při starých čtečích hrozících ztrátou nových polí prokázat round-trip nebo bezpečné odmítnutí. V A prověřit, zda současný čteč knihovny ignoruje neznámé položky; neprohlásit kompatibilitu bez zápisového testu. Případná nekompatibilita vyžaduje ochranu a bezpečný rollback z předmigrační zálohy.

## 8. Checkpointy a navržený testovací rozpočet

| Blok | Obsah | Brána |
|---|---|---|
| A — audit | Lifecycle, formát knihovny/recovery, Backup V2 po 0.6.0, UX tabů a knihovny, autoritativní identita | baseline, rozhodnutí o optional workspace backup a asociaci |
| B — relace | MM-DM-01/02 | 3 mapy, dirty, konflikt, zrušení a recovery |
| C — knihovna | MM-DM-03/04 | podskupiny, hledání, archiv/koš/externí metadata |
| D — integrace | MM-DM-05, vizuál, kvalifikace | Windows otevření, obnova, izolovaný kandidát |

Reprezentativní dataset: 3 otevřené mapy po 10–30 uzlech, jedna mapa 200 uzlů s více listy a přílohou, knihovna cca 20 spravovaných map (včetně koše/archivu) a 3 externí reference, z toho jedna nedostupná. Ověřit import z reálného starého `library.json` a backup před změnou, obnovu do druhého profilu, chybu zápisu/kolizi, skutečný případ dvou zotavených map. Výkon: čas přepnutí dokumentu, zobrazení knihovny a hledání stejné fixture; miniatury se nesmí generovat celé synchronně. Nezvyšovat skutečné limity na základě stresu nesouvisejícího s používáním. UI světlo/tma, malé/běžné/max okno, 100/150 % DPI, více tabů a dlouhé názvy. Navržený čas cílených testů 5–10 min/blok, závěrečné relevantní ověření do 15 min bez buildu; fyzický NAS nebo skutečnou registraci vyžádat pouze podle schváleného scénáře, kompletní relevantní regrese před vydáním dle AGENTS.md. Rozpočet před zahájením potvrdit.

## 9. Definition of Done

- [ ] Relace dokumentů jsou nezávislé včetně dirty, historie, listů, recovery a konfliktu.
- [ ] Správa skupin, štítků, náhledů, vyhledávání, archivu/koše funguje nad stejnou knihovnou.
- [ ] Smazání externího odkazu nikdy nesmaže originál; koš je obnovitelný a kolize bezpečné.
- Asociace .mmind není součástí 0.7.0 (nápad do budoucna, oddíl 0).
- [ ] Knihovna, mapy a grafické prostředky přežijí backup/restore bez ztrát; záloha `workspace.json` není součástí 0.7.0.
- [ ] Ověřená kompatibilita, izolovaný kandidát a skutečná vizuální i funkční kontrola.

## Práce, předání a vydání

- Před zahájením přečíst aktuální AGENTS.md a relevantní dokumentaci, ověřit Git status, vzdálenou větev, baseline a že jiný agent v projektu nepracuje. Bez schválení nevytvářet worktree/klon ani neprovádět pull.
- Po schválení zadání realizovat bloky plynule. Každý dokončený blok sestavit, cíleně ověřit a dokumentovat v tomto souboru; commit/push na pracovní větev pouze v rámci odsouhlaseného oprávnění. Nepřidávat nové funkce či zátěžové testy mimo rozpočet bez souhlasu.
- Při známém riziku ztráty dat zastavit dotčenou práci; běžné vady uvnitř rozsahu samostatně opravit a cíleně ověřit. Neopakovat plošnou kvalifikaci po každé kosmetické opravě.
- Na konci doložit Release win-x64, skutečně spuštěný izolovaný kandidát v `artifacts/mm-dm/candidate` s identitou buildu, snímky reálného UI, přehled PASS/FAIL/NOT RUN, případná omezení a postup regenerace. Nezapisovat do ostrého profilu ani nepoužít ostré mapy pro poruchové testy. Respektovat schválené postupy pro `artifacts/current` a kandidáty podle aktuálního AGENTS.md.
- Autorské ověření nenahrazuje nezávislé review. Praktické vyzkoušení a schválení vydání jsou samostatné brány; kompletní relevantní regrese před vydáním dle AGENTS.md a odsouhlaseného rozpočtu. Verze, CHANGELOG, main a produkční build měnit až při schváleném vydání. Čísla sdílených komponent určit podle skutečného diffu; bez zbytečných změn.
- Žádné automatické vydání ani rozsah navíc. Nové RH-ID přidělit jen v souladu s roadmapou, nikoliv v tomto plánu.

## Stav předání

Kód píše cloudové vlákno projektu RadimHUB (od 26. 12. 2026 znovu, viz oddíl 0).

| Oblast | Stav |
|---|---|
| Plán MM-DM | Rozsah, testy a akceptace schváleny 25. 12. 2026 (oddíl 0) |
| Blok B: záložky, relace, ukládání, zotavení | ROZPRACOVÁNO, kód napsán v commitu `e32acf9`, nejde sestavit, netestováno |
| Blok C: knihovna, hledání, archiv, koš | NOT STARTED |
| Blok D: Backup V2, vizuální kontrola, dotčené testy | NOT RUN |
| Kandidát, nezávislé review, vydání | NOT RUN |

### Co je napsané (vše v `src/Modules/Mastermind/`)

- `MapSession.cs`: stav jedné otevřené mapy (historie, soubor, zotavovací kopie, výběr, zoom a posun) a jména zotavovacích kopií.
- `FileIdentity.cs`: pozná, že dvě cesty vedou na tentýž soubor.
- `DocumentTabs.cs`: pruh záložek s tečkou neuložených změn, zavřením a tlačítkem plus.
- `Workspace.Sessions.cs`: nejvýš 8 map, otevření, přepnutí a zavření mapy. `history` a `source` jsou teď vlastnosti, které vedou na aktivní mapu.
- `Workspace.Files.cs`: ukládání s řešením konfliktu, odmítnutí Uložit jako do souboru z jiné záložky, zavírání, zmrazení a zotavení přes všechny mapy.
- Menší úpravy: `Workspace.cs`, `Workspace.Input.cs` (Ctrl+PageUp/PageDown, Ctrl+F4), `Workspace.Toolbar.cs`, `Workspace.NodeContent.cs` (odkaz do jiné mapy otevře záložku), `Viewport.cs`.

### Proč to nejde sestavit

Sestavení modulu hlásí 4 chyby se dvěma příčinami:

1. Chybí `DisplayName(MapSession)` (`Workspace.Files.cs:80`, `Workspace.Sessions.cs:133`). Má vrátit název mapy z knihovny, jinak název souboru bez přípony; počítej i s novou mapou bez souboru.
2. `Leave()` a `Enter(MapSession)` ve `Workspace.Sessions.cs` zakrývají události `Control.Leave` a `Control.Enter` (CS0108). Přejmenuj je i jejich volání, například na `LeaveMap` a `EnterMap`.

S provizorní opravou obou příčin se v pracovní kopii modul sestavil bez chyb. Celé řešení, projekt testů ani běh aplikace s novým kódem ověřeny nebyly.

### Co zbývá v bloku B

- `tests/RadimHub.Tests/MastermindTests.cs:431` čte `history` reflexí jako pole; je z něj vlastnost, použij `GetProperty`. Ostatní testy čtou `recovery.mmind`, první mapa proto toto jméno zachovává.
- `PlatformSbTests` a `PlatformSb3Tests` čtou reflexí jména `workspace`, `Document`, `Apply`, `HasUnsavedChanges` a `DiscardForAppClose`. Nepřejmenovávej je.
- Napsat testy: tři nezávislé mapy, limit 8, tentýž soubor podruhé, Uložit jako do otevřeného souboru, konflikt revize, selhání zápisu, zrušené zavření, obnova dvou map po pádu se stejným SHA-256 originálů, zmrazení všech map. Dialogy lze v testu nahradit statickým háčkem `Prompt`.
- Zkontrolovat záložky očima: světlý a tmavý motiv, malé okno, 100 % a 150 % DPI, dlouhé názvy.

### Rozhodnutí pro blok C

- Zotavovací kopie: `recovery.mmind` (shodně s 0.6.2), další mapy `recovery-2.mmind` atd.
- Katalog dostane číslo schématu 2 a novější odmítne. ID položek se odvodí z cesty, ID skupin z názvu, aby opakované čtení starého katalogu dalo stejný výsledek. Přibude nadřazená skupina s ochranou proti cyklu, štítky, stav aktivní/archiv/koš a volitelný název. Staré textové pole skupiny zůstane vyplněné.
- Vše musí fungovat v `library.json` i `library.mmpack`.
- Před prvním zápisem schématu 2 ulož kopii původního katalogu mimo `managed/maps`; `MastermindTransfer.ValidateLiveNames` tam cizí soubory odmítne a záloha by selhala.
- Přejmenování mění jen název v knihovně, soubor a odkazy na něj zůstanou. Obnova z koše při shodě názvu dostane odlišený název.
- Trvalé smazání jen uvnitř spravované složky: nejdřív položka z katalogu, potom soubor; při chybě položku vrátit. Odebrání externího odkazu soubor nikdy nesmaže.
- Uložit jako nesmí přepsat soubor mapy z archivu nebo koše. Otevření mapy z koše nabídne obnovení.
- Duplikát dostane nové ID dokumentu a odkazy na sebe sama se přesměrují do něj.
- Limit 63 spravovaných map zahrnuje archiv i koš; hláška to má říct.
- Hledání běží na pozadí, výsledky drží podle cesty a času změny, otevřené mapy čte z paměti a koš vynechá. Miniatury se kreslí postupně, s omezenou mezipamětí mimo zálohu.
- Spravované soubory bez položky v katalogu (vznikly dřívějším „Odebrat z knihovny“) nemaž, jen je nahlas.
- Verze dat v Backup V2 zůstává 1. Zvýšení by zastavilo automatické zálohy, dokud uživatel znovu neuloží jejich nastavení.
- Při přestavbě dialogu „Knihovna map“ uprav i jeho test v `MastermindTests.cs` (přibližně řádek 684).

### Testy na Windows

Přepínače `RadimHub.Tests.exe`, každý samostatně:

- blok B: `--mastermind-model`, `--mastermind-nc`, `--mastermind-gs`, `--mastermind-gs-rf`, `--mastermind-ds`, `--mastermind <složka>`
- bloky C a D navíc: `--mastermind-gs-storage`, `--mastermind-backup <složka>`, `--plat-sb1`, `--plat-sb3`

Výchozí stav: na `main` `4d0aa1a` prošlo v cloudu přes Wine 17 z 23 kontrol z `model`, `nc`, `gs`, `gs-rf`, `gs-storage` a `ds`. Pět selhalo na oprávnění složek, které Wine nesplní, a NC-01 potřebuje archivovanou DLL 0.4.0 v `artifacts/mm-nc/baseline-0.4.0/`. Na Windows výchozí běh neproběhl, takže při selhání nejdřív ověř, zda padá i na `main`.

Zkušební sestavení: `RadimHub.Shell` s `-p:MastermindCandidate=true` do `artifacts/candidates/mastermind/app`, data ve vedlejší složce `data`. Ostrý profil ani skutečné mapy nepoužívej; verze 0.6.2 by při zápisu zahodila nová pole katalogu.

**Další krok:** opravit obě příčiny výše, sestavit, dopsat testy a ověřit blok B, potom commit a push na tuto větev. Následuje blok C. Zde průběžně uvádět SHA, testy, výsledky, vady, neověřené oblasti a další krok.
