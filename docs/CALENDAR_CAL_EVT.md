# RadimHub / RadimNexus – CAL-EVT: modernizace událostí Calendaru

**17. 12. 2026 · vydání CAL-EVT-R02**
Uživatel schválil vydání z `9085afa`, merge do main, push a produkční Release win-x64 do `artifacts/current`. Praktickou kontrolu vydané verze provede sám. Stav kandidátů níže je historický.

## 1. Zadání a priority

RadimHub je název projektu a repozitáře. RadimNexus je produktový název aplikace. Nejde o rebranding.

Uživatel stanovil následující pořadí vývoje:

1. Dokončení modernizace Calendaru (CAL-EVT).
2. Mastermind RH-065 – první vydání MM-01 až MM-03.

Mastermind nyní neimplementuj.

Aktualizuj pořadí priorit v ROADMAP.md a odstraň rozpory mezi aktuálním stavem a historickými záznamy, aniž bys mazal historii rozhodnutí.

Cílem CAL-EVT je modernizace práce s událostmi při zachování stávajícího rozděleného pracovního prostředí Calendaru, kompatibility dat a bezpečnosti Backup V2.

Inspirací je ergonomie Google Calendaru, nikoliv kopírování jeho kompletního uživatelského rozhraní nebo cloudové infrastruktury.

## 2. Příprava

- Načti AGENTS.md a respektuj všechna pravidla projektu.
- Synchronizuj aktuální main a ověř čistotu pracovního stromu.
- Založ větev `feature/calendar-event-modernization`.
- Prostuduj ROADMAP.md, CALENDAR_RH077.md, aktuální implementaci Calendaru, designový standard, datové kontrakty a integraci Backup V2.
- Vycházej z posledního vydání, nikoliv ze zastaralých stavů dokumentace.
- Vytvoř dokument etapy `docs/CALENDAR_CAL_EVT.md` jako průběžný záznam implementace, rozhodnutí, testů a předání.
- Zaznamenej výchozí commit, verze komponent a skutečný stav datových schémat.

## 3. CAL-EVT-01 – Audit, datový model a kompatibilita

### 3.1 Audit

Prověř zejména:

- Existující typy poznámek a událostí.
- Reprezentaci začátku, konce a délky.
- Podporu celodenních a vícedenních událostí.
- Události přes půlnoc.
- Identitu záznamů a jejich ukládání.
- Editor událostí a ochranu rozpracovaných změn.
- Zobrazení událostí v týdenním a denním panelu.
- Hledání, kopírování týdne, InfoCenter, Domů a Backup V2.
- Stávající časovou sémantiku a případné implicitní konverze časových pásem.

Rozšiřuj existující architekturu. Nevytvářej paralelní datový model bez důvodu.

### 3.2 Časová sémantika

Calendar je osobní offline kalendář.

Výchozí produktová sémantika:

- Časové události reprezentují lokální občanský čas.
- Událost zadaná na 09:00 se nesmí samovolně přesunout na jinou hodinu při změně časového pásma operačního systému.
- Nepřeváděj lokální občanský čas implicitně na UTC.
- UTC používej tam, kde jde o skutečný technický okamžik, například čas vytvoření či změny záznamu, pokud to odpovídá stávajícímu kontraktu.
- Celodenní události reprezentuj pomocí kalendářních dat, nikoliv pomocí UTC půlnoci.
- Interní intervaly používej jako polootevřené: začátek včetně, konec výlučně.
- Konec jedné události shodný se začátkem druhé není překryv.
- Událost končící přesně o půlnoci se nezobrazuje jako událost následujícího dne.
- Celodenní událost má v UI konečné datum včetně posledního dne. Převod na interní výlučný konec musí být jednoznačný.
- Délka běžné události odpovídá rozdílu lokálních občanských časů, nikoliv automaticky fyzicky uplynulému času v UTC.

### 3.3 Letní a zimní čas

Pro lokální časovou osu stanov explicitní a konzistentní chování:

- Neexistující občanský čas při jarním přechodu nesmí být tiše posunut na jinou hodinu.
- Dvojznačný občanský čas při podzimním přechodu nesmí vést k náhodné konverzi nebo duplikaci záznamu.
- Calendar bez podpory časových pásem pracuje s občanským časem; nesmí předstírat přesnou reprezentaci fyzického okamžiku.
- Při zobrazení a editaci upozorni na neexistující nebo dvojznačný čas, pokud jej lze spolehlivě určit v aktuálním místním časovém pásmu.
- Změna časového pásma nebo pravidel letního času nesmí sama přepsat uložené události.
- Při případném budoucím převodu na skutečný okamžik musí být nejednoznačnost výslovně vyřešena.

Před implementací porovnej tuto sémantiku se stávajícím modelem. Pokud je s ním zásadně neslučitelná nebo by vyžadovala reinterpretaci existujících dat, předlož konkrétní konflikt k rozhodnutí.

Nevytvářej obecný systém časových pásem, synchronizaci ani cestovní režim.

### 3.4 Identita událostí a budoucí opakování

Každá událost musí mít stabilní identitu nezávislou na názvu, datu, čase a pozici v uživatelském rozhraní.

- Editace ani přesun nesmí měnit identitu existující události.
- Vícedenní událost je jeden záznam.
- Kopie události má novou identitu.
- Identita musí být zachována při uložení, načtení, migraci a odpovídající obnově zálohy.
- Budoucí integrace Memoir–Calendar musí mít možnost odkazovat na stabilní identitu události.

Již v CAL-EVT-01 navrhni kompatibilní budoucí reprezentaci opakování:

- Identita série.
- Stabilní identita nebo jednoznačný klíč výskytu.
- Identifikace původního výskytu i po jeho přesunu.
- Samostatná úprava výskytu.
- Výjimka a odstranění výskytu.
- Dopady na zálohování, obnovu, kopírování a odkazy.

Cílem je vyhnout se pozdějšímu přepisování identity všech událostí.

Neimplementuj zatím engine opakování, generování výskytů ani spekulativní infrastrukturu. Nepřidávej nepotřebná produkční pole pouze pro hypotetické budoucí funkce.

### 3.5 Migrace a ochrana dat

Pokud je nezbytná migrace:

- Musí být bezpečná, opakovatelná a odolná proti přerušení.
- Zachovej identitu a význam existujících záznamů.
- Před změnou vytvoř odpovídající ochrannou kopii.
- Zabraň tichému přepsání nebo ztrátě dat.
- Neznámou nebo nepodporovanou verzi schématu bezpečně odmítni.
- Nepovoluj automatický downgrade dat.
- Starší poznámky bez času automaticky nepřeváděj na celodenní události.
- Ověř kompatibilitu starých dat, nových dat a starších vydaných verzí aplikace.

Rozlišuj zpětnou kompatibilitu čtení starých dat novou verzí a dopřednou kompatibilitu čtení nových dat starší verzí.

Dopředná kompatibilita není automaticky zaručena. Pokud starší aplikace nová data bezpečně nezpracuje, musí být tato skutečnost explicitně zaznamenána a zohledněna v ochraně kandidáta a obnově záloh.

### 3.6 Brána architektonického rozhodnutí

Pokračuj bez dalšího schválení, pokud audit neodhalí:

- Zásadní konflikt se stávající časovou sémantikou.
- Neřešitelnou kompatibilitu nebo riziko ztráty dat.
- Potřebu změnit formát kontejneru Backup V2.
- Nutnost rozšířit schválený produktový rozsah.

Při blokaci předlož konkrétní nález, varianty řešení a doporučení. Pokračuj v nezávislých bezpečných částech.

## 4. CAL-EVT-02 – Jednotný editor událostí

Modernizuj existující editor.

Požadované funkce:

- Název události.
- Datum a čas začátku.
- Datum a čas konce.
- Přímé zadání délky.
- Předvolby délky 15, 30, 60, 90 a 120 minut.
- Celodenní režim.
- Podpora událostí přes půlnoc.
- Podpora vícedenních událostí.
- Zachování délky při změně začátku.
- Automatická synchronizace konce a délky.
- Srozumitelná validace neplatného časového rozsahu.

V celodenním režimu skryj nepotřebná časová pole.

Datum konce celodenní události prezentuj uživateli včetně posledního dne.

Nevytvářej několik samostatných editorů pro jednotlivé typy událostí.

Místo konání, popis a barva nejsou automaticky součástí této etapy. Zachovej existující relevantní funkce; nové doplňkové atributy vyžadují schválení.

### 4.1 CAL-EVT-R01 – Oddělení navigace a editace

Levý panel týdne:

- Slouží k výběru dne.
- Kliknutí ani dvojklik neotevírá editor a nevytváří poznámku.
- Zachovává datum, jmeniny a zvýraznění dnešního a vybraného dne.
- Zachovává stručný přehled událostí a poznámek příslušného dne.
- Vícedenní události zohledňuje ve všech dotčených dnech.
- Neobsahuje samostatné editační akce.

Neodstraňuj z týdenního panelu užitečný přehled obsahu pouze proto, že přestává sloužit k editaci.

Pravý panel:

- Slouží k vytváření, zobrazování a editaci událostí.
- Obsahuje explicitní akci „+ Událost“.
- Zachovává časovou osu.
- Obsahuje samostatný pás celodenních událostí.
- Zachovává dostupnost starších poznámek bez času.

Vizuálně navazuj na aktuální design RadimNexusu a modernizované Nastavení. Použij existující společné ovládací prvky.

### 4.2 Poznámky bez času

Poznámky bez času zůstávají samostatným typem obsahu.

- Zobrazuj je v oddělené kompaktní části denního panelu, označené například „Poznámky dne“.
- Nezaměňuj je s celodenními událostmi.
- Neumisťuj je na konkrétní hodinu.
- Zachovej jejich vytváření, editaci, hledání a dostupnost.
- Zachovej jejich význam při kopírování týdne a zálohování.

Využij existující poznámkovou funkcionalitu Calendaru. Nevytvářej druhý Memoir.

### 4.3 Ochrana rozpracovaných změn

Ochrana rozpracovaného editoru musí platit při:

- Změně dne.
- Změně týdne.
- Přechodu na jiný modul.
- Zavření záložky Calendaru.
- Ukončení aplikace.
- Obnově zálohy.
- Jiné operaci, která by mohla nahradit nebo zneplatnit editovaná data.

Použij existující lifecycle kontrakty a ochranné mechanismy Shellu.

Podle kontextu nabídni uložení, zahození změn nebo zrušení operace. Obnova zálohy nesmí pokračovat přes nevyřešený konflikt s rozpracovaným editorem.

Minimalizace do tray nesmí sama způsobit ztrátu rozpracovaných změn.

## 5. CAL-EVT-03 – Zobrazení událostí

Implementuj nebo doplň:

- Samostatný pás celodenních událostí nad časovou osou.
- Zobrazení vícedenních událostí ve všech dotčených dnech.
- Korektní zobrazení časových událostí přes půlnoc.
- Ořez časových bloků na hranici dne.
- Rozlišení souběžných a překrývajících se událostí.
- Čitelné zobrazení krátkých událostí.
- Samostatné zobrazení poznámek bez času.
- Přirozené chování při změně velikosti okna a podporovaném DPI.

Vícedenní událost musí být jeden datový záznam, nikoliv sada nezávislých kopií.

Zachovej existující pravidla CAL-R10 pro přesnou reprezentaci času, růžovou linku aktuálního času, výběr týdne a jmeniny.

Zobrazení pokračující události nesmí měnit její skutečný začátek, konec ani identitu.

## 6. CAL-EVT-04 a CAL-EVT-05 – Rozšíření k rozhodnutí

### CAL-EVT-04 – Přímá manipulace s událostmi

Připrav konkrétní návrh:

- Vytvoření události výběrem časového rozsahu myší.
- Přesun události tažením.
- Změna délky tažením za okraj.
- Přesnost času a krok časové mřížky.
- Chování na hranici dne.
- Ochrana proti nechtěné změně.
- Alternativní ovládání editorem a klávesnicí.

### CAL-EVT-05 – Opakované události

Navazuj na identitní a datový návrh z CAL-EVT-01.

Připrav konkrétní návrh:

- Denní, týdenní, měsíční a roční opakování.
- Ukončení opakování.
- Úprava celé série.
- Úprava jednotlivého výskytu.
- Výjimky a odstranění výskytu.
- Chování při přesunu výskytu.
- Dopady na ukládání, hledání, kopírování a zálohování.
- Pravidla pro neexistující kalendářní datum, například 31. den kratšího měsíce nebo 29. únor.
- Omezené generování výskytů podle skutečně potřebného rozsahu.

Tyto dva bloky zatím neimplementuj. Jejich konkrétní rozsah musí schválit uživatel.

Nezastavuj kvůli nim ostatní schválenou práci.

## 7. CAL-EVT-06 – Integrace

Prověř a podle potřeby uprav dotčené cesty:

- Hledání v Calendaru.
- Kopírování týdne.
- InfoCenter.
- Živé údaje na Domů.
- Backup V2.
- Existující vazby a budoucí kompatibilitu s Memoirem.

Nevytvářej v této etapě novou integraci Memoir–Calendar. Ta má vlastní budoucí rozsah.

### 7.1 Hledání

- Zachovej dostupnost starších poznámek bez času.
- Vícedenní událost nesmí být bezdůvodně vracena jako několik nezávislých výsledků.
- Výsledek musí otevřít správnou událost a relevantní den.
- Při hledání podle období zohledni průnik události s hledaným intervalem, nikoliv pouze datum jejího začátku.
- Respektuj polootevřené časové intervaly.

### 7.2 Kopírování týdne

Nejdříve ověř skutečné chování existující funkce.

Výchozí požadovaná pravidla:

- Zdrojový týden je interval od pondělí včetně do následujícího pondělí výlučně.
- Kopíruj události, jejichž skutečný začátek spadá do zdrojového týdne.
- Událost, která začala před zdrojovým týdnem a pouze v něm pokračuje, automaticky nekopíruj.
- Událost začínající ve zdrojovém týdnu a pokračující do dalšího týdne kopíruj jako jeden úplný záznam.
- Zachovej lokální čas, délku, celodenní charakter a relativní den týdne.
- Posun prováděj podle kalendářních dat, nikoliv prostým přičtením UTC hodin.
- Každá skutečně vytvořená kopie dostane novou identitu.
- Poznámky bez času kopíruj podle jejich kalendářního data.
- Neměň původní záznamy.

Opakované kopírování nesmí tiše vytvářet nechtěné duplicity.

Použij existující bezpečný mechanismus náhledu, detekce konfliktů nebo potvrzení, pokud je dostupný. Jinak navrhni minimální řešení, které umožní rozlišit přeskočení pravděpodobné duplicity od záměrného vytvoření další kopie.

Neslučuj události automaticky pouze podle shodného názvu.

Pokud existující funkce kopírování týdne kopíruje pouze poznámky, změnu jejího rozsahu na události zdokumentuj a předlož k potvrzení. Do té doby zachovej její stávající chování.

### 7.3 InfoCenter a Domů

- Zohledni skutečný interval události.
- Vícedenní událost musí být relevantní ve všech dotčených dnech.
- Celodenní události nesmí být prezentovány jako události začínající o půlnoci.
- Zachovej správné rozlišení poznámek a událostí.
- Zabraň duplicitnímu započítávání stejného záznamu.
- Zachovej stávající uživatelské volby a bezpečné čtecí kontrakty.
- Neinicializuj celý modul Calendar pouze kvůli získání stručného přehledu, pokud existuje vhodné čtecí rozhraní.

### 7.4 Backup V2 – hranice kompatibility

Rozlišuj tři samostatné vrstvy:

1. Formát kontejneru `.rhbackup`.
2. Verzi datového schématu nebo kontraktu komponenty Calendar.
3. Konkrétní uložená data Calendaru.

Přidání polí do dat Calendaru samo o sobě nemusí znamenat změnu formátu kontejneru Backup V2.

Pokud stávající kontrakt umožňuje bezpečně uložit a rozlišit novější schéma Calendaru, využij jej.

Prověř:

- Capture nových dat.
- Validaci archivu.
- Náhled obnovy.
- Obnovu staré zálohy novou aplikací.
- Obnovu nové zálohy novou aplikací.
- Pokus o obnovu nové zálohy starší vydanou aplikací.
- Sloučení a nahrazení dat v podporovaném rozsahu.
- Zachování identity událostí.
- Chování při nepodporovaném schématu.

Starší aplikace nesmí při obnově novějších dat tiše zahodit neznámá pole, reinterpretovat události nebo přepsat existující data neúplným výsledkem.

Pokud starší vydaná verze nedokáže novější komponentu bezpečně odmítnout, jde o kompatibilitní blokaci, kterou nelze vyřešit pouze tvrzením, že nový kód je bezpečný.

Předlož řešení a omezení distribuce k rozhodnutí.

Zachovej ochranné body návratu, transakční obnovu, validaci, řízený restart a další existující ochrany Backup V2.

Formát kontejneru neměň bez nezbytného důvodu a samostatného schválení.

## 8. Bezpečnost kandidátního sestavení

Tato pravidla platí pro celou etapu, nikoliv pouze pro automatizované testy.

- Nepoužívej ostrý uživatelský profil.
- Nepřepisuj `artifacts/current`.
- Kandidát musí používat samostatný, explicitně určený datový kořen.
- Použij existující mechanismus izolovaných profilů, pokud je bezpečný a vhodný.
- Samotné umístění EXE v jiné složce nepovažuj za izolaci dat.
- Kandidát nesmí při chybném spuštění automaticky přejít na výchozí ostrý datový kořen.
- Ochranu ověř před otevřením dat, spuštěním migrace nebo automatického zálohování.
- Pokud nelze izolaci spolehlivě zajistit, kandidáta nepředávej jako bezpečně spustitelný.
- Neumožni souběžný zápis kandidáta a vydané aplikace do stejného profilu.
- Ověř chování zámků, tray aktivace a mechanismu jediné instance.
- Kandidát nesmí nechtěně měnit ostré nastavení, autostart, plán automatických záloh ani produkční evidenci.
- Pro praktické ověření lze použít explicitně vytvořenou izolovanou kopii uživatelských dat.
- Kopii nikdy automaticky nesynchronizuj zpět do ostrého profilu.

Předání musí obsahovat přesný bezpečný příkaz nebo postup spuštění kandidáta a vysvětlení, kde jsou jeho data uložena.

Migrace ostrého profilu je přípustná až po schválení vydání, s odpovídající ochranou dat a doloženým postupem návratu.

## 9. Testování

Testovací rozsah stanov podle AGENTS.md a skutečného rizika změn.

Používej malé izolované profily a cílené scénáře.

### 9.1 Datový model a čas

- Běžná časová událost.
- Velmi krátká událost.
- Celodenní událost.
- Vícedenní celodenní událost.
- Událost přes půlnoc.
- Událost končící přesně o půlnoci.
- Vícedenní časová událost.
- Překrývající se události.
- Dvě bezprostředně navazující události.
- Změna začátku při zachování délky.
- Neplatný časový rozsah.
- Přelom týdne, měsíce a roku.
- Přestupný rok.
- Jarní změna času.
- Podzimní změna času.
- Změna časového pásma bez přepsání uložených událostí.
- Stabilita identity při editaci, uložení a načtení.
- Kompatibilita starších dat.
- Poznámky bez času.

Pro časové scénáře používej deterministické testy, nikoliv čekání na skutečnou změnu času nebo nevratnou změnu systémového nastavení.

### 9.2 Uživatelské rozhraní a lifecycle

- Výběr dne bez otevření editoru.
- Zachování stručného týdenního přehledu.
- Přechod mezi dny a týdny.
- Vytvoření a editace události v pravém panelu.
- Zobrazení celodenních událostí a poznámek bez času.
- Ochrana rozpracované editace při změně dne, týdne a modulu.
- Zavření záložky a aplikace.
- Minimalizace do tray a návrat.
- Obnova zálohy při rozpracované editaci.
- Oba motivy.
- Relevantní velikosti pracovní plochy a podporované DPI.

### 9.3 Integrace

- Hledání časových, celodenních a vícedenních událostí.
- Hledání poznámek bez času.
- Hledání události zasahující do hledaného období.
- Kopírování týdne.
- Událost přesahující hranici zdrojového týdne.
- Opakované kopírování a ochrana proti duplicitám.
- Zachování identity zdrojových záznamů a nové identity kopií.
- InfoCenter a Domů.
- Aktualizace přehledů po editaci a odstranění události.
- Záloha, validace, náhled a obnova.
- Kompatibilita starších a novějších záloh.
- Bezpečné odmítnutí nepodporovaného schématu.
- Izolace kandidátního profilu.
- Odmítnutí nebezpečného spuštění kandidáta.

Pokud je to možné, přilož skutečné snímky nového editoru, týdenního přehledu a denní pracovní plochy.

Neprováděj rozsáhlé syntetické zátěžové testy ani dlouhou plošnou regresi bez schválení.

Rozlišuj PASS, FAIL a NOT RUN. Autorské ověření nevydávej za nezávislé review.

## 10. Pravidla realizace a předání

- Realizuj CAL-EVT-01, 02, 03 a 06 jako jednu souvislou pracovní etapu.
- Návrh identity budoucího opakování zpracuj již v CAL-EVT-01.
- CAL-EVT-04 a 05 zpracuj návrhově.
- Po jednotlivých ucelených blocích vytvoř samostatný commit a push.
- Průběžně aktualizuj dokument etapy.
- Dodržuj schválený rozsah.
- Nepřidávej nesouvisející funkcionalitu.
- Neprováděj plošný refactoring.
- Nezahajuj Mastermind.
- Neměň čísla vydaných verzí.
- Neslučuj do main.
- Připrav samostatné spustitelné kandidátní sestavení s povinnou izolací dat.
- Nepřepisuj `artifacts/current`.

Pokud narazíš na skutečnou blokaci, zdokumentuj ji a pokračuj v ostatních nezávislých schválených částech.

Nezastavuj se po každém dílčím kroku.

## 11. Závěrečné předání

Na konci proveď autorské review všech změn a předlož:

1. Přehled dokončených bloků.
2. Výchozí a výsledný stav datového modelu.
3. Přesnou časovou sémantiku.
4. Migrační postup a kompatibilitu verzí.
5. Návrh identity budoucích opakovaných událostí.
6. Kompatibilitní matici Backup V2.
7. Výsledky testů.
8. Snímky uživatelského rozhraní, pokud byly pořízeny.
9. Návrhy CAL-EVT-04 a 05 včetně doporučeného rozsahu.
10. Známá omezení a zbývající rizika.
11. Cestu ke kandidátnímu sestavení.
12. Přesný postup jeho bezpečného spuštění.
13. Umístění izolovaných dat.
14. Poslední commit a potvrzení push.
15. Podklady pro nezávislé review včetně rozsahu diffu.
16. Autorský verdikt GO / CONDITIONAL GO / NO-GO výhradně pro praktické ověření.

## 12. Brána vydání

Autorské GO pro praktické ověření není schválením vydání.

Před vydáním musí následovat:

1. Nezávislé review agentem, který změny neimplementoval.
2. Vyřešení blokujících nálezů a cílené ověření oprav.
3. Rozhodnutí uživatele o CAL-EVT-04 a CAL-EVT-05.
4. Praktické ověření kandidáta v izolovaném profilu.
5. Výslovné schválení vydání uživatelem.
6. Schválení verzí, merge do main a finální sestavení.
7. Bezpečné nasazení s ochranou ostrých dat.

Případnou výjimku z nezávislého review nebo kvalifikačního rozsahu může schválit pouze uživatel.

Mastermind bude zahájen až po uzavření Calendaru a samostatném schválení implementačního zadání.
## Stav předání

17. 12. 2026, základ be552144f74ec48e0a9426ad116cb954d1762cfe. Shell 0.12.0, Calendar 0.6.2, Controls a Core 0.6.0, Integration a Backup 2.1.0, Restore 1.1.0, Storage 1.0.0, Memoir 0.1.1. Vydání ani změna verzí nejsou schválené.

Audit RH-077 potvrzuje GUID a pořadí, datum From až To včetně, schéma 1 poznámky, 2 navíc detail a nominální start HH:mm s délkou do konce dne. UTC se používá pro technické měření okna Undo. Hledání i společný čtecí přehled Domů a InfoCenter již pracují s průnikem dat. Editor se přesouvá mezi týdnem a dnem a při ztrátě fokusu ukládá. Osa potřebuje denní výřez. Kopírování bylo pouze textové. Uživatel schválil navíc kopii poznámek i událostí do vybraného týdne s náhledem a volbou duplicit.

### Návrhy čekající na rozhodnutí

04. Výběr prázdného úseku otevře editor, přesun za tělo zachová délku, spodní okraj mění konec. Po překročení systémového prahu tahu zobrazit náhled, kroky 15 min relativně k originálu, Alt po minutě. Na okraji dne zastavit, přesah dokončit v editoru. Enter potvrdí, Esc nebo ztráta zachycení zruší. Stejná pole přístupná přes Tab i bez myši.

05. GUID stávajícího záznamu bude ID série. Klíč výskytu tvoří ID série a původní občanské datum a čas (u celodenního pouze datum). Přesun i samostatná změna jsou výjimky pod původním klíčem, odstranění je potlačující výjimka. Odkazy Memoiru použijí GUID a volitelný klíč. Denní, týdenní, měsíční a roční krok od kotvy, konec počtem platných výskytů, posledním datem včetně nebo bez konce. Neplatné datum přeskočit bez posunu kotvy. Při změně celé série předem vyřešit osiřelé výjimky. Ukládat a obnovit pravidlo a výjimky společně ve vyšším schématu, konflikty podle klíče. Generovat jen pro průnik s oknem včetně délky před jeho začátkem, dohledat přesunuté výjimky a deduplikovat. Hledání stránkovat po obdobích. Týden kopírovat jako jednotlivé výskyty s novými GUID. Bez produkčních polí do schválení.

PASS kontrola main a verzí. Implementace a testy zatím NOT RUN. Dále model a ochrana migrace.

01 hotovo. Ukládáme poslední dotčený den To pro průnik s původními dotazy, výlučná hranice celého dne je To + 1, časová From + start + durationMinutes. Pouze příznak allDay=true nebo přesah vyžaduje 3. Před zvýšením existujícího schématu WriteMigration ověří kopii a atomickou publikaci, po nejistém výsledku blokuje zápis. Bez automatického snížení. Kontejner V2 i payload 2 zůstávají. PASS 16 model/schema/migration. Dále UI a integrace, skutečná obnova zatím NOT RUN.

02/03 společný blok kvůli jedinému hostiteli formuláře. PASS build Shell, CAL-EVT UI (světlý/tmavý 1400×850 a 990×650, kontrola skutečných snímků v artifacts/cal-evt/shots), 4 UI restore, 5 model/délky/překryvy včetně DST. Vlevo pouze výběr, vpravo poznámky, celý den a čas. Při navigaci uložení nebo blokace, při skrytí zůstává formulář události živý, zavření nabízí volbu. Fyzické vyšší DPI, skutečný exit a tray zatím NOT RUN. Dále 06.

06. Tlačítko kopie nabízí text (Ctrl+Shift+C) nebo cílový týden. Náhled počítá shody celého NoteDraft, ve výchozím stavu se přeskočí. Jediný zápis má nové GUID. Hledání přijímá i 2026-12-01..2026-12-07 porada (včetně obou dat), otevře první den průniku. Domů a InfoCenter sdílejí CalendarTransfer.Read, bez inicializace editoru. Memoir beze změny.

PASS 4 datové testy včetně kopie, 13 transfer/layout, 3 Domů, UI a vizuální kontrola náhledu. PASS Backup.Compatibility.Tests s CAL_EVT_OLD_DLL ukazující na vydanou knihovnu 0.6.2. Skutečný archiv a jeho projekce, náhled, Merge/Replace, rollback a přerušení procesu. Kombinovaný scénář s nečitelným layoutem. Samostatný běh starého EXE NOT RUN.

| Archiv V2 / Calendar | Příjemce 0.6.2 | Příjemce CAL-EVT |
|---|---|---|
| payload 1 / schéma 1, payload 2 / 1–2 | původní kontrakt | PASS v adaptérech, bez downgrade |
| payload 2 / 3 | PASS odmítnutí Decode před obnovou (JsonException pro allDay), samotné 3 odmítá kontrola verze | PASS |
| vyšší payload nebo schéma | mimo kontrakt | PASS odmítnutí |

Zbývá izolované sestavení a závěrečné review.

### Autorské review 17. 12.

Opraveno při kontrole diffu a testů. Sjednocen limit pro slot a datum (366 dotčených dní), přesun celodenního začátku drží počet dnů. Změněný čas nového konceptu i bez názvu blokuje obnovu. Varování u začátku nebo konce v místním DST se zobrazuje v editoru, na ose se značkou a v nápovědě. Bez volby skutečného okamžiku. Čas 24:00 značí konec zadaného dne. Zachována zkratka 00:00 po nenulovém začátku při shodě dat. 00:00–00:00 v témže dni je neplatné. Schéma 3 nemění minuty na UTC.

PASS 22 model/Timed/unknown schema, 19 cílených UI editoru a CAL-R10 včetně syntetických 100/125/150/200 %, ST-A a ST-B se syntetickými profily, testy Delete, Enter a přehledu. Dřívější FAIL testu vyžadujícího zákaz vícedenní události vyřešen kontrolou obráceného i platného intervalu. Další FAIL odhalily ztracené limity týdne a problém s fokusem po otevření poznámky z hledání. Po opravě PASS oba. Poznámku vybere denní seznam, událost otevře editor. Při dalším průchodu 18/19, Enter v LegacyEditorKeepsHidden jednou neuložil změnu, tři následné cílené běhy PASS bez změny testu. Příčina neurčena, ověřit při nezávislém review. Testy se překrývají, počty nesčítat. Další krok je ověření izolace finálního kandidáta.

### Závěrečné předání kandidáta

**CONDITIONAL GO výhradně pro praktické ověření v izolaci.** Rozsah 01, 02, R01, 03 a 06 implementován. 04 a 05 zůstávají návrhy. Mastermind nezahájen. Autorské review není nezávislé. Před vydáním projít brány oddílu 12. Pro Calendar doporučuji při vydání posoudit MINOR s výslovným omezením dopředné kompatibility a pro Shell PATCH za lifecycle a přehled. Backup, Integration, Restore a Controls bez změny kódu. Čísla verzí beze změny.

Z kořene repozitáře spusťte v PowerShellu `& .\artifacts\cal-evt\Start-CAL-EVT.cmd`. Místní spouštěč kontroluje SHA-256 EXE a DLL Shellu a Calendaru, nastaví jen pro potomka RADIMHUB_CAL_EVT_ROOT a spustí `artifacts/cal-evt/app/RadimHub.Shell.exe`. Data jsou v `artifacts/cal-evt/data`, kalendář v `Modules/Kalendar/calendar.json` pod tímto kořenem. Nepoužívat jiný profil ani přenášet data zpět. Pro jiný počítač se vyžaduje místní sestavení (.NET 10 Desktop, Windows x64). Spouštěč a snímky v ignorovaných artifacts se nepřenášejí. Reprodukce z kořene v novém PowerShellu:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false -p:CalendarCandidate=true -o artifacts/cal-evt/app
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$env:RADIMHUB_CAL_EVT_ROOT = Join-Path (Get-Location) 'artifacts\cal-evt\data'
& .\artifacts\cal-evt\app\RadimHub.Shell.exe
```

Pouze sestavení s CalendarCandidate=true má ochranu. Ověření pevné cesty z metadat, umístění aplikace, proměnné a LocalStoragePath před inicializací. Specifické GUID, exkluzivní zámek, izolovaný Pathfinder a HubPaths, bez registrace autostartu a startu plánovače. PASS Release x64, chybějící a chybná cesta 64, obsazený zámek 73, vytvoření Recovery a Shell, řádné ukončení, kontrola otisků --check. Druhá instance skončila 0, IsIconic původního okna se změnilo z true na false. Vynucené spuštění WindowStyle Hidden při prvním pokusu okno nezviditelnilo, tento režim pro praktický test nepoužívat. Snímky skutečného WinForms testovacího hostitele v artifacts/cal-evt/shots (editor, day, small, copy × Light/Dark).

NOT RUN fyzická vyšší DPI, čtečka, kompletní regrese, plný starý EXE, souběh s ostrou aplikací, ruční průchod kandidátem včetně řízeného restartu po obnově. Ověřeno pouze synteticky nebo cíleně podle výsledků výše. Uživatel při praktickém ověření vyzkouší Enter po návratu z jiného okna, tray s konceptem, zavření, kopii a obnovu pouze syntetických dat. Bez migrace ostrého profilu. Před případnou pozdější migrací po schválení uzavřít aplikaci, uchovat ověřenou zálohu i původní profil. Pro návrat nejprve uchovat novější změny zvlášť, při vypnutých procesech obnovit ověřený předmigrační stav včetně odpovídající verze aplikace. Nové záznamy ve starém stavu nebudou. Samotné nahrazení EXE není bezpečný návrat.

Nezávislé review na větvi feature/calendar-event-modernization, `git diff be552144f74ec48e0a9426ad116cb954d1762cfe...HEAD`. Zkontrolovat zejména inkluzivní To vůči půlnoci, přechod 2 → 3, zpracování konfliktů při Merge, aktivaci a zavření Shellu, neuložené koncepty a izolaci před inicializací. Staré nesledované soubory Python cache mimo rozsah zůstaly nedotčené.

## CAL-EVT-FIX · vypořádání nezávislého review

Výchozí c523cfe, stejná větev. Schváleny pouze RV-01 až 07 (Update, Enter, kopie týdne, komentáře, starý Shell s Backup V2, přetečení a řazení), malé cílené testy a nový izolovaný kandidát. Beze změny verzí a vydání. Následující záznamy aktualizují stav předání výše.

### Stav předání po datovém bloku

- EVT-RV-01 potvrzen. Produkční UI volá Update(id, draft), starší signatura se v repozitáři používá jen v testech. Při chybějícím konci drží délku časované i celodenní události. Výslovný konec odporující časové délce odmítá společný validátor. GUID, pořadí a detail zůstávají.
- EVT-RV-03 potvrzen. Náhled kontroluje cílový týden a materializuje všechny posuny ještě před tvorbou kopií, zápis převádí výjimku rozsahu na BookResult.Fail. Při přetečení poslední položky zůstávají dokument i bajty původní.
- EVT-RV-04 potvrzen. Komentáře rozlišují schéma 3, limit editoru 366 dní a jednotlivý den osy (1440 minut).
- EVT-RV-06 potvrzen. Rozdíl v long, převod až po kontrole. Test zahrnuje 2 982 617 dní (dříve přetečení na krátký interval), krajní data, obrácení rozsahu a limit 366 dní.
- EVT-RV-07 potvrzen. Agenda, týden, text, Upcoming včetně Domů a hledání s počátkem řadí podle denního výřezu, poté podle pořadí. Původní záznam beze změny.

PASS 8 cílených datových testů a 2 UI scénáře. Vizuální kontrola continuationLight a continuationDark v artifacts/cal-evt/shots ukazuje pokračování od 00:00 před novou událostí 00:05. Otevřené RV-02 a RV-05, finální sestavení dosud NOT RUN.

### EVT-RV-02 · focus a potvrzení

FAIL před opravou a PASS po opravě pro skutečnou závadu CommitOnOutsideClick. Myš na nefokusovatelném nadpisu zařadila potvrzení do fronty. Když před jeho zpracováním vznikl další koncept, callback uložil i druhou poznámku. Doplněna kontrola generace také při odložené změně výběru dne. Leave již generaci kontroloval. Obě cesty odchodu a kliku mimo formulář vynechávají časované události, proto tím nelze vysvětlit historický výsledek LegacyEditorKeepsHidden.

Testovací Key posílal Enter skutečně fokusovanému prvku po Pump, aniž kontroloval cíl. V testu obnovené události byl se zaměřenými podrobnostmi deterministicky reprodukován stejný výsledek (název zůstal v konceptu, 0 Submit a 0 Changed). To odpovídá významu Enter v detailu. Po ztrátě aktivace a návratu do názvu 1 Submit a 1 Changed. Test nyní odlišuje špatný cíl, změnu generace, počet potvrzení a zápisů, modifikátory a chybu uložení. Historický běh tyto údaje neměl, konkrétní příčina zůstává neprokázaná. Ztráta řádně doručeného Enteru v produkci nepotvrzena. PASS 7 UI scénářů včetně původního testu, R12, obou nových reprodukcí a ochrany při přechodu a obnově. Kontrola editorDark.png.

### EVT-RV-05 · vydaná aplikace

PASS v kompletním vydaném Shellu 0.12.0 s Calendarem 0.6.2. Vlastní testovací proces načetl vydané DLL přímo z artifacts/current, nastavil RadimHub.IsolatedDataRoot na nový syntetický profil a spustil ShellApplication.Run s vypnutou registrací jediné instance kvůli současně běžícímu ostrému procesu. Standardní vstupní EXE se směrováním do běžící instance NOT RUN. Přes Nastavení → Zálohování → Obnova a RestorePage.Open načteny tři skutečné archivy z kandidáta. Kontrola se schématem 2 povolila výběr Calendaru i náhled. Stejná data se schématem 3 a zvlášť 3 s allDay byla odmítnuta při importu s obecnou chybou. Výběr, náhled i aplikace plánu zůstaly zakázané. Po každé volbě i po ukončení bajtově shodný calendar.json, žádná obnovovací transakce ani částečný zápis. V soukromých archivech pouze kontrolní záloha a technické soubory importu. Lokální host a protokol artifacts/cal-evt/rv05/Program.cs a result.log. Další krok je závěrečná kontrola sestavení.

### Závěrečný stav CAL-EVT-FIX

Kód odpovídá f3279ef. PASS Release win-x64 s CalendarCandidate=true, původní spouštěč po změně otisků odmítl spuštění (65), aktualizovaný --check vrátil 0. Chybějící i jiný kořen 64, obsazený zámek 73. PASS start přes Start-CAL-EVT.cmd, správná cesta procesu a titulek izolovaného profilu, reagující okno a řádné ukončení. Spouštěč i data zůstávají na cestách výše. Bez změny verzí a bez publikace do current. Plošná regrese, fyzické vyšší DPI a nezávislá kontrola oprav NOT RUN. Rozsah pro review git diff c523cfe...HEAD. Autorský verdikt CONDITIONAL GO pouze pro praktické ověření. Při něm zopakovat Enter při změně fokusu, zejména s otevřenými podrobnostmi. Původní příčinu historického selhání nelze uzavřít s jistotou.

## CAL-EVT-R02 · editor záznamů a oddělení pracovních ploch

Výchozí commit 5c966b9. Praktická zkouška schválila přepracování editoru jako samostatný blok před akceptací vzhledu. Týdenní řádky slouží k přehledu a navigaci. Odstraněno jejich rozhraní pro hostování editoru. Kliknutí, dvojklik, Enter a výběr stejného dne nevytvářejí záznam. Delete a místní nabídka úpravy zůstávají na záznamech v panelu dne. Ctrl+Z pro vrácení smazání funguje v panelu dne. Tlačítko kopie týdne nabízí obě existující akce. Rozpracovaný editor při změně dne či týdne dál používá ochranu CAL-EVT.

Jedna horní nabídka typu obsahuje Událost, Celodenní událost a Poznámku. + Událost a klik do osy začínají v režimu Událost. + Poznámka otevře přímo Poznámku. Přepnutí zachová text, detail a vybraná data. Čas a délka se skryjí mimo režim Událost a vrátí se při návratu. Pokud uživatel mezitím změní datum, délka se odvodí z nového intervalu a zadaných hodin. Pole délky přijímá vlastní hodnotu a přilehlá nabídka má pět předvoleb. Ctrl+T otevře typ, Alt+šipka dolů u délky předvolby, Ctrl+D přesune fokus do podrobností. Terminologii a obsluhu popisuje KALENDAR.md.

### Stav předání CAL-EVT-R02

- PASS 23 vybraných UI scénářů během vývoje, 7 finálních cílených scénářů editoru, výběru a klávesnice, 4 UI scénáře obnovy. Počty zahrnují překryv testů.
- První kontrola rozložení odhalila překryv prázdné nápovědy přes horní okraj výběru typu. Po skrytí prázdného popisku PASS při 96 DPI, 840 × 600 i 1280 × 800 ve světlém a tmavém motivu. Vyšší fyzické DPI, čtečka a plošná regrese NOT RUN.
- Snímky skutečného WinForms okna v artifacts/cal-evt/r02-shots. event, allDay a note ve variantách Light a Dark. small zachycuje editor u užšího panelu.
- PASS Release win-x64 s CalendarCandidate=true v artifacts/cal-evt/app-r02. Start-CAL-EVT-R02.cmd ověřil otisky a bezpečně odmítl sdílený profil při běžícím předchozím kandidátu. Přímý start s nesprávným nebo chybějícím kořenem vrátil 64. Izolovaná data zůstávají v artifacts/cal-evt/data. První spuštění celého R02 s tímto profilem čeká na zavření původního kandidáta.
- Autorský verdikt CONDITIONAL GO pro praktické ověření. Vzhled čeká na souhlas uživatele.

## Stav předání · vydání 17. 12. 2026

Schválení uživatele uzavírá 01–03, R01, R02, 06 a opravy review. Calendar 0.7.0 přidává práci s událostmi a kopii týdne. Shell 0.12.1 upravuje přehled Domů. Další změny Shellu pro izolaci se zapínají jen při sestavení kandidáta. Backup, Integration, Restore a Controls zůstávají beze změny. 04 a 05 zůstávají v roadmapě, Mastermind nezahájen.

- PASS při vydání v Release na syntetických datech. Calendar 13/13 (model, hranice, migrace, neznámé schéma a ochrana před přepsáním), Domů 2/2 (popisky a počty).
- Převzato z nezměněného kódu R02 a FIX výše včetně vizuální kontroly při 96 DPI a odmítnutí schématu 3 ve verzi 0.6.2. Od `9085afa` se změnila jen čísla verzí, changelogy a dokumentace.
- NOT RUN další kandidát, nové nezávislé review a plošná regrese podle rozhodnutí uživatele. Vyšší fyzické DPI a čtečka zůstávají neověřené. Praktický test vydání provede uživatel.
- Produkční sestavení na dalším počítači vyžaduje novou publikaci Shellu pro Release win-x64 bez CalendarCandidate. Git adresář `artifacts/current` nepřenáší. Před prvním použitím uchovat profil a ověřenou zálohu podle [návodu](KALENDAR.md#návod). Publikace sama data nemigruje.
