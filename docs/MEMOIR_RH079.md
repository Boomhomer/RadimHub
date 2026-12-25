# Memoir RH-079 – etapy MEM-01 až MEM-03

Pracovní větev `feature/memoir` (z `main` 03b8c06). Produktový rámec: [ROADMAP – RH-079](ROADMAP.md#rh-079--memoir).

## Schválené zadání MEM-01 (14. 12. 2026)

Jedno zadání s pěti průběžnými bloky, bez samostatných schvalovacích bran mezi nimi. Průběžné commity a push
výhradně na `feature/memoir` jsou schváleny; žádný merge do `main`, tag, vydání ani změna verzí existujících komponent.

- **MEM-01A – ADX-F04:** uspořádané Classic Grid se stylem Classic. Jednotná velikost aktivních karet, zarovnané
  nadpisy a karty, přirozené zalamování, připravované položky rozlišitelné a respektují skrytí. Opravit jen společnou
  nebo Classic Grid logiku; ostatní tři layouty beze změny.
- **MEM-01B – ADX-F05:** Nastavení jako plnohodnotná záložka. Jedna instance z karty Domů i z hlavičky, přepnutí jinam
  ji nezavírá, návrat zachová sekci a koncept, nové otevření po zavření začíná na Vzhledu. Zavírání stejnými prostředky
  jako ostatní záložky; ochrana konceptů profilů zůstává; Domů je nezavíratelné.
- **MEM-01C – modul a lokální data:** samostatný modul Memoir v kategorii Organizace a plánování, registrovaný
  stávajícím mechanismem, verze přes `ComponentVersion`. Hierarchie bloky → stránky → textové bloky a barevné lístky;
  vytvořit, přejmenovat, odstranit, přesun stránky mezi bloky; potvrzení mazání; stabilní ID. Lokální JSON s RTF,
  typem, nadpisem, barvou, polohou a velikostí; verzované schéma, atomický zápis, poškozený vstup se nepřepisuje.
- **MEM-01D – editor a Sticky Notes:** tři panely (bloky, stránky, editor), nástrojová lišta a hledání nahoře.
  Textové bloky a barevné lístky na posuvné ploše, RichTextBox, volitelný nadpis, přesun za úchyt, změna velikosti.
  Světlý i tmavý motiv. Bez nekonečného plátna, zoomu, kreslení a spojnic.
- **MEM-01E – formátování, hledání, ukládání:** tučné, kurzíva, podtržení, odrážky přes RichTextBox; hledání v názvech a
  čitelném textu; automatické ukládání s krátkým odkladem, dokončení při změně stránky, zavření a ukončení; viditelný
  stav uložení; chyba zápisu nezahodí obsah.

**Testování:** nejvýše 10 minut cíleného ověřování na blok mimo sestavení; izolovaná data (nejvýše 5 bloků, 20 stránek,
50 poznámek); praktická vizuální kontrola obou motivů, běžného a menšího okna. Žádná plošná regrese, benchmarky ani
kvalifikace; finální vydání patří do MEM-03. Po MEM-01 kompletní Release win-x64 v `artifacts/current/`.

**Mimo rozsah:** obrázky, přílohy, kreslení, tabulky, checklisty, odkazy mezi stránkami, šablony, historie změn,
import/export, pokročilé nástěnky, cloud a synchronizace.

### Závazné rozhodnutí pro MEM-02 (jen dokumentace)

Připnuté poznámky na Domů budou jediná společná volitelná komponenta (pracovně `HomeNotesBoard`), nezávislá na čtyřech
rozloženích. Společný kontejner Domů řídí umístění a viditelnost (Dashboard Workspace přirozeně střed, Classic Grid
prostor pod kartami), respektuje InfoCenter a hodiny. Přepnutí layoutu nemění obsah ani připnutí. Přímá editace téže
poznámky z Domů i Memoiru nad jedním úložištěm, bez kopií. Součástí MEM-02 je integrace dat Memoiru do Backup V2
včetně obnovy. MEM-01 nástěnku, připínání ani integraci záloh neimplementuje.

## Realizace

### MEM-01A – Classic Grid (ADX-F04)

Příčina: `HubHome.ArrangeClassic` skládal kategorie jako masonry – každou do právě nejnižšího sloupce. Malé kategorie
(Katalogy, Soubory, Systém) se tak hromadily pod sebou v posledním sloupci a každá řada kategorií měla jiný horní okraj.
Připravované položky navíc měly vlastní mřížku (Scribe přes dva sloupce karet).

Oprava: kategorie tečou v pevném pořadí po řádcích jedné sloupcové mřížky. Kategorie zabírá tolik sloupců, kolik má
nejširší řada jejích položek, a nevejde-li se, začne nový řádek; kategorie jednoho řádku sdílejí horní okraj.
Připravované položky leží na sloupcích karet (vlastní výška a čárkovaný styl zůstávají). Pro výpočet počtu sloupců
Classic Grid počítá i zobrazené připravované položky. Dashboard, Dock a Editorial beze změny.

### MEM-01B – Nastavení jako záložka (ADX-F05)

Příčina: Nastavení nebylo záložkou, ale překryvem pracovní plochy. Každé otevření modulu nebo Domů volalo
`LeaveSettings` (skrytí s potvrzením konceptu), tlačítko v hlavičce Nastavení přepínalo a každé zobrazení skočilo na Vzhled.

Oprava: Nastavení má v hlavičce vlastní záložku (`HubHeader.SettingsId`) se stejným ovládáním jako moduly – křížek,
prostřední tlačítko, Delete, Ctrl+W, kontextová nabídka, Ctrl+1–9, Ctrl+Tab. Přepnutí jinde jen skryje plochu (sekce
a koncept zůstávají). Opakované otevření aktivuje existující instanci. Zavření záložky projde stávající kontrolou
`CanLeave` (běžící práce, potvrzení konceptu), uvolní instanci a další otevření začne na Vzhledu. Esc v Nastavení
vrací na předchozí pohled a záložku ponechá. Ukončení aplikace potvrzuje koncept i ze skrytého Nastavení.

### MEM-01C – modul a lokální data

Projekt `src/Modules/Memoir` (`RadimHub.Memoir`, verze 0.1.0 – nevydáno), registrovaný v `ShellComposition` se
sdílenou zápisovou branou `Lifecycle.EnterWriter`; karta v kategorii Organizace a plánování za Kalendářem, vlastní
vizuální identita (motiv Notebook, limetkový akcent). Verze přes `ComponentVersion.Of(typeof(MemoirModule))`.

**Umístění dat (vstup pro MEM-02 / Backup V2):** `%LOCALAPPDATA%\RadimHub\Modules\Memoir\memoir.json`, jediný soubor,
`schema: 1`. Struktura: `notebooks[] → pages[] → notes[]`; každá položka má stabilní GUID `id`. Poznámka nese `kind`
(`text`/`sticky`), volitelný `title`, `rtf` (zdroj formátování), `text` (čitelný text pro hledání), `color` (jen lístek,
pevná paleta 6 barev) a logické (96 DPI) `x`, `y`, `width`, `height`. Zápis přes `RadimHub.Storage.DocumentFile`
(dočasný soubor, WriteThrough, kontrola SHA-256 před nahrazením) pod sdílenou branou zápisu. Poškozený, neplatný nebo
novější soubor se nepřepíše: modul se otevře jen pro čtení s upozorněním. Externí změna souboru během běhu zablokuje
další zápis. Selhání zápisu (I/O) se hlásí a další pokus může uspět. Backup V2 zatím Memoir nezahrnuje (MEM-02).

### MEM-01D – editor a Sticky Notes

Tři panely: postranní panel bloků (`ModuleSidebar`), seznam stránek (220 px, pod 1000 px šířky 180 px) a editor
s nástrojovou lištou a hledáním. Plocha stránky se posouvá (`AutoScroll`, rozsah dle poznámek), poznámky jsou
`NoteBlock`: úchyt pro přesun, volitelný nadpis, nabídka „⋯“ (barva lístku, odstranit), RichTextBox, roh pro změnu
velikosti. Psaní polohu nemění; poloha a velikost se ukládají v logických pixelech, takže přežijí změnu DPI.

### MEM-01E – formátování, hledání, ukládání

B / I / U a odrážky (tlačítka i Ctrl+B/I/U, Ctrl+Shift+L) přes RichTextBox; vložení schránky jen jako prostý text.
Hledání (bez ohledu na velikost písmen a diakritiku) prochází názvy bloků, stránek, nadpisy a čitelný text, nikdy RTF.
Výsledek otevře stránku a označí nález. Ukládání 800 ms po poslední změně, okamžitě při změně stránky/bloku,
zavření záložky a ukončení aplikace. Stav „Neuloženo / Uloženo H:mm / Neuloženo – chyba zápisu“ je v editoru.
Při selhání zůstávají úpravy v paměti, záložka se nezavře bez potvrzení a při ukončení aplikace modul nabídne
zkopírování textu dotčených stránek do schránky.

## Stav předání

| Blok | Stav |
| --- | --- |
| MEM-01A | Hotovo, ověřeno |
| MEM-01B | Hotovo, ověřeno |
| MEM-01C | Hotovo, ověřeno |
| MEM-01D | Hotovo, ověřeno |
| MEM-01E | Hotovo, ověřeno |

**Testy MEM-01C–E (Debug, `RadimHub.Tests --memoir`, izolované dočasné adresáře, 3 bloky / 3 stránky / 4 poznámky):**
12/12 PASS – úložiště (round trip, poškozený/novější/neplatný soubor se nemění, externí změna blokuje, selhání zápisu
a další úspěšný zápis), hledání (diakritika, velikost písmen, nikdy RTF), struktura (vytvořit, přejmenovat, přesun
stránky, mazání s potvrzením), poznámky po restartu (obsah, formát, barva, poloha, velikost), automatické ukládání
a selhání, režim jen pro čtení, integrace do Shellu (karta v kategorii, záložka drží stránku, zavření ukládá, verze
z csproj). Vizuální kontrola Memoiru 1280×820 a 840×560 a hledání v obou motivech PASS (po zúžení stránek opraveno
zalomení nadpisu „Stránky“ a zbytečný vodorovný posuvník plochy).

**Neprovedeno:** fyzické DPI nad 100 %, ruční běh na osobních datech (osobní profil se testy nedotkl), rozsáhlá data.
**Známá omezení:** nenadepsaný lístek ukazuje tlumený zástupný text „Nadpis“; seznam výsledků hledání je max. 40 položek.

**Testy (Debug, `RadimHub.Tests --memoir`):** MEM-01A geometrie Classic Grid (3 velikosti okna × připravované
zobrazené/skryté, přepnutí layoutu a zpět) PASS; MEM-01B scénář záložky Nastavení PASS. Vizuální kontrola snímků
Classic Grid 1000×700, 1280×860, 1920×1080 a záložky Nastavení v obou motivech PASS.

**Dotčené regrese (`--radimnexus --only "RN-02.1|RN-03.1|RN-03:|ADX"`):** 32/35 PASS v prvním běhu. Tři testy
upraveny na schválené nové chování (tlačítko Nastavení už nepřepíná zpět, záložka Nastavení je v pořadí záložek)
a znovu PASS. `close button, middle click and drag & drop` selhal jednou v dlouhém běhu na simulaci kliknutí po
zrušeném tažení a samostatně dvakrát prošel; kód `HubTab` se nezměnil – nestabilní test, nesouvisející.

**Neověřeno:** fyzické DPI 125–200 % (pouze 100 % na tomto PC).

## Závěrečný report MEM-01 (14. 12. 2026)

- **Výsledek:** bloky MEM-01A–E hotové a ověřené. Commity `721f77a` (A, B) a `cd3c65f` (C–E) na `feature/memoir`,
  stav vzdálené větve ověřen přes `git ls-remote`. Bez merge do `main`, tagu a vydání.
- **Verze:** existující komponenty beze změny (Shell 0.8.0). Nový modul Memoir má 0.1.0, v CHANGELOGu vedený jako nevydaný.
- **Sestavení:** kompletní Release win-x64 (framework-dependent) z `cd3c65f` v `artifacts/current/RadimHub.Shell.exe`;
  před výměnou neběžel žádný proces RadimHubu. Git `artifacts/` nepřenáší – druhý počítač potřebuje nové sestavení.
- **Testy:** viz Stav předání – Memoir 12/12 PASS, vizuální kontrola PASS, dotčené regrese 34/35 (1 nestabilní, nesouvisející).
  Neprovedeno: plná regrese a benchmarky (mimo zadání), DPI nad 100 %, ruční práce s osobními daty.
- **Zbývá / další krok:** MEM-02 (sdílená nástěnka `HomeNotesBoard` na Domů, integrace Memoiru do Backup V2) podle
  rozhodnutí výše; MEM-03 finální vydání. Ani jedno nebylo zahájeno.

## Schválené zadání MEM-02 (14. 12. 2026)

Navazuje na MEM-01 na `feature/memoir`; průběžný commit a push schváleny výhradně na této větvi. Bez merge, vydání,
změn verzí existujících komponent a bez zahájení MEM-03. Nejjednodušší bezpečné řešení, žádný nový framework.

- **MEM-02A – připnutí a jeden aktuální stav:** „Připnout na Domů / Odepnout z Domů“ pro textové bloky i lístky,
  viditelné a trvalé; připnutí není kopie. Stabilní GUID, minimální rozšíření modelu, staré schéma 1 bez nových polí
  funguje. Jeden sdílený stav s koordinovaným zápisem; zavření záložky Memoiru připnutí neruší. Přechody zachovají
  neuložené změny, formát i stav chyby zápisu. Přesun stránky připnutí zachová, potvrzené smazání poznámky, stránky
  nebo bloku připnutí odstraní, odepnutí poznámku nemaže. Ochrana jen pro čtení platí i na Domů.
- **MEM-02B – sdílená nástěnka Domů:** jedna komponenta umístěná společným kontejnerem Domů ve všech čtyřech
  rozloženích (Dashboard volná střední plocha, Classic pod kartami, Dock a Editorial dostupná pracovní plocha).
  Volitelná, jedno okamžitě ukládané nastavení v Nastavení → Vzhled, výchozí vypnuto; skrytí nemění připnutí.
  Přizpůsobí se menšímu oknu, nepřekrývá hodiny ani InfoCenter, přepnutí layoutu nemění obsah ani neztratí úpravu.
  Karty s nadpisem, barvou a formátovaným obsahem; přímá editace, odepnutí, otevření originálu v Memoiru; znovu použít
  `NoteBlock`, bez druhého editoru; prázdný stav s odkazem do Memoiru; bez přesunu a změny velikosti na Domů.
  Ukládání stejným mechanismem (800 ms, přechody, zavření, ukončení), chyby viditelné. Bez pollingu souboru.
- **MEM-02C – Backup V2 a obnova:** Memoir v katalogu komponent a skutečné cestě V2 (výběr, zachycení, náhled,
  obnova, spravované zálohy). Data `memoir.json` schéma 1 včetně hierarchie, textu, formátu, barvy, polohy, velikosti,
  připnutí; preference nástěnky v příslušné komponentě (Shell). Neuložené úpravy vyřešit před zachycením i obnovou,
  nikdy nehlásit zálohu neuložených změn, stará instance nesmí přepsat obnovená data. Starší archivy bez Memoiru
  kompatibilní a nesmažou aktuální poznámky. Cesty V1 beze změny, žádné automatické přepsání poškozených dat.
  Ověřit skutečný round trip V2 na izolovaném profilu.

**Testování:** nejvýše 10 minut cíleného ověřování na blok, malé izolované profily (≤ 5 bloků, 20 stránek,
50 poznámek), žádné benchmarky, plná regrese ani matice. Povinná vizuální kontrola všech čtyř rozložení, světlý
i tmavý motiv, běžné i menší okno; neověřené DPI uvést. Po etapě kompletní Release win-x64 v `artifacts/current/`.

**Mimo rozsah:** obrázky, přílohy, kreslení, checklisty, tabulky, šablony, historie, import/export bloků, cloud,
další rozložení a změny ostatních modulů.

## Realizace MEM-02

### MEM-02A – připnutí a sdílený stav

- Model: `MemoirNote.Pinned` (`pinned` v JSON) se zapisuje jen při `true`, takže soubor bez připnutí zůstává bajtově
  shodný a dál má `schema: 1`; starší soubor bez pole se načte beze změny. Pořadí na Domů = pořadí v dokumentu.
- `MemoirSession` je jediný stav modulu: dokument, úložiště, časovač 800 ms, příznaky Neuloženo / chyba zápisu,
  režim jen pro čtení (blokace, obnova, ukončení). Pohledy (`MemoirWorkspace`, `MemoirHomeBoard`) se k ní přihlásí
  přes `IMemoirView`; každý zápis nejprve potvrdí rozepsaný text všech pohledů. Při zobrazení pohled načte změny
  ostatních; `NoteBlock.Reload` nikdy nepřepíše rozepsaný text.
- Session vlastní `MemoirModule`, ne záložka: zavření záložky jen uloží a uvolní UI, nástěnka i připnutí žijí dál.
  Ukončení aplikace volá `StopNotes` i pro modul, jehož záložka nebyla otevřena.
- Nabídka „⋯“ poznámky má „Připnout na Domů / Odepnout z Domů“, připnutá poznámka nese značku špendlíku. Smazání
  poznámky, stránky či bloku odstraní poznámku i s připnutím; přesun stránky ji nemění.
- **Pozor:** sestavení z MEM-01 (nevydané) pole `pinned` nezná a při uložení by připnutí zahodilo.

### MEM-02B – nástěnka na Domů

- `MemoirHomeBoard` (nadpis „Připnuté poznámky“, stav uložení, upozornění, prázdný stav s tlačítkem „Otevřít
  Memoir“). Karty jsou `NoteBlock` s `Movable = false` (bez úchytu a rohu) v mřížce: min. 240 px, max. 4 sloupce,
  výška 150–260 px. Nabídka karty: Otevřít v Memoiru (i dvojklik na záhlaví) a Odepnout z Domů.
- Umístění řídí `HubHome.PlaceBoard` v jediném společném kontejneru: Classic pod kartami (hodiny za nástěnkou),
  Dashboard pod přehledem a před hodinami (v úzkém okně za přehledem), Dock mezi přehledem a dokem, Editorial
  v pravém sloupci pod přehledem (v úzkém okně za přehledem). InfoCenter ani hodiny se nepřekrývají, delší obsah
  se posouvá stávajícím posuvníkem Domů.
- Nastavení → Vzhled → „Připnuté poznámky Memoiru na Domů“ (`HomeAppearance.Notes`, výchozí vypnuto, okamžité
  uložení do `Shell/settings.json`, výchozí hodnota se nezapisuje).

### MEM-02C – Backup V2 a obnova

- Nová komponenta `Memoir` (`BackupComponentIds.Memoir`) v `HubComponents.Required` → výchozí výběr ruční, plánované
  i spravované zálohy V2 a sdíleným registrem i V1. Payload v1 (`MemoirTransfer`): bloky → stránky → poznámky se
  všemi poli včetně `pinned`. Cíl obnovy `memoir.notes`: nahrazení, nebo sloučení po blocích (konflikt identity
  KeepLocal / UseIncoming; sloučení, které by zdvojilo ID, se odmítne). Preference nástěnky je v komponentě Shell
  (vzhled Domů).
- Před zachycením i obnovou se neuložené úpravy uloží (`SaveDraftsAsync` začíná Memoirem; ruční záloha V2 volá
  `SaveForBackup`). Pokud zápis selže, záloha ani obnova nezačne a uživatel dostane pokyn. Obnova zmrazí session
  (`TryFreeze`), takže stará instance už nic nezapíše; po obnově se Shell restartuje.
- Archiv bez Memoiru: komponenta v náhledu chybí a aktuální poznámky zůstanou beze změny. Poškozený soubor Memoiru
  se nezálohuje (zachycení selže s chybou) ani automaticky nepřepíše (čtení přes stávající validaci úložiště).
- Plánovaná automatická záloha zachytí uložený soubor; běžná úprava je uložena nejpozději do 0,8 s.

## Stav předání MEM-02

| Blok | Stav |
| --- | --- |
| MEM-02A | Hotovo, ověřeno |
| MEM-02B | Hotovo, ověřeno (vizuálně 100 % DPI) |
| MEM-02C | Hotovo, ověřeno round trip V2 na izolovaném profilu |

**Testy (Debug, `RadimHub.Tests --memoir`, izolované dočasné adresáře, 2 bloky / 3 stránky / ≤ 6 poznámek):**
17/17 PASS za 42 s (MEM-01 12 testů + 5 nových): sdílené připnutí mezi Memoirem a Domů (přechody, zavření záložky,
přesun a smazání stránky, odepnutí, chyba zápisu sdílená oběma pohledy), ochrana jen pro čtení na Domů, umístění
nástěnky ve 4 rozloženích × 2 velikosti okna × InfoCenter bez překryvu hodin/přehledu/karet, round trip Backup V2
(ruční záloha s neuloženou úpravou → změna → náhled a obnova → restart → obsah, formát, poloha, připnutí; archiv bez
Memoiru zachová poznámky) a snímky.

**Vizuální kontrola:** Classic, Dashboard (i s InfoCenterem), Dock, Editorial; tmavý i světlý; 1280×860 a 900×640,
včetně snímků posunutých k nástěnce. PASS – nástěnka nic nepřekrývá, karty čitelné v obou motivech.

**Dotčené regrese (cíleně podle diffu):** `--settings-shell` 7/7 (3 s), `--settings-integration` 15/15 (3 s),
`--radimnexus` 50/51 (136 s), `--settings-composition` 17/22 (138 s), `--settings-backup-ui` 0/1 (15 s). Všech 7
selhání způsobil očekávaný nový počet komponent (5 → 6, Memoir v hostiteli a v názvech výběru); testy upraveny
a znovu PASS (composition 5/5 za 40 s + 1/1 za 19 s, RN-01 1/1 za < 1 s, backup UI 1/1 za 86 s včetně snímků
stránek záloh při 100–200 % logického měřítka).

**Známé nesouvisející selhání:** `Independent module versions and API compatibility` (výchozí sada) čeká Shell
0.7.0, ale Shell je od `eeff2cc` 0.8.0; soubor testu ani verze Shellu se v MEM-02 nezměnily.

**Neprovedeno / neověřeno:** fyzické DPI nad 100 % pro nástěnku, plná regrese (mimo zadání, patří do MEM-03),
ruční práce s osobními daty a zálohy na NAS.
**Známá omezení:** nástěnka nemá vlastní řazení (pořadí podle Memoiru); velmi dlouhá poznámka se na kartě posouvá
uvnitř; sestavení MEM-01 by připnutí při uložení zahodilo a vydaný Shell 0.8.0 by při uložení
nastavení vynechal `appearance.notes` (nástěnka by se znovu skryla, připnutí v Memoiru zůstanou).

## Závěrečný report MEM-02 (14. 12. 2026)

- **Výsledek:** MEM-02A–C hotové a ověřené. Commit `cef58f5` na `feature/memoir`, stav vzdálené větve ověřen přes
  `git ls-remote`. Bez merge do `main`, tagu a vydání; MEM-03 nezahájeno.
- **Verze:** beze změny (Shell 0.8.0, Memoir 0.1.0 nevydán, změny Shellu, Core, Integration a Backup čekají na
  vydání v MEM-03). CHANGELOG Memoiru má záznam „Nevydáno – MEM-02“.
- **Sestavení:** kompletní Release win-x64 (framework-dependent) z `cef58f5` v `artifacts/current/RadimHub.Shell.exe`
  (35 s); před výměnou neběžel žádný proces RadimHubu, osobní data se nespouštěla. Druhý počítač potřebuje nové
  sestavení.
- **Testy:** viz Stav předání MEM-02. Memoir 17/17 PASS (42 s), vizuální kontrola 4 rozložení × 2 motivy × 2 okna
  PASS, dotčené regrese po úpravě očekávaného počtu komponent PASS; jedno známé nesouvisející selhání (test verzí).
- **Připravenost:** vhodné k osobnímu používání. Nástěnku zapnout v Nastavení → Vzhled, poznámku připnout v Memoiru
  přes „⋯“. Před přechodem doporučena záloha V2 (Memoir je nyní v ní).
- **Další krok:** MEM-03 – praktické dokončení a vydání (verze, plná regrese před vydáním, DPI nad 100 %).

## Schválené zadání MEM-03 (14. 12. 2026)

Dokončení a první vydání Memoiru na `feature/memoir` bez rozšiřování produktu (reference: předání MEM-02 `3f94a3e`).
Bez System Tray, Scribe, Calendar Integration a odstranění V1.

- **MEM-03A – praktické dokončení:** zachovat vše z MEM-01/02; řešit jen konkrétní vady bránící používání (případně
  Radimovy poznatky v jejich rozsahu). Srovnat zastaralý test verzí se skutečným verzováním, ne jen kvůli průchodu.
  Ověřit rozdíl ruční/plánované zálohy vůči neuloženým změnám (plánovač nepředělávat, záloha nesmí tvrdit, že obsahuje
  neuložené změny). Zdokumentovat omezení downgrade a chybějící vlastní řazení nástěnky.
- **MEM-03B – předvydávací kontrola:** uživatel 14. 12. 2026 schválil **výjimku z úplné regrese**: cílená kontrola
  dotčených cest (Memoir, Shell, Core, Integration, Backup, sdílený registr V1, počet komponent) do ~10 minut
  s převzetím doložených výsledků nezměněných cest MEM-01/02; malé izolované profily, žádné osobní údaje.
- **MEM-03C – kandidát a dokumentace:** návrh verzí jen dotčených komponent a texty changelogů ke schválení (změny
  verzí, merge, tag a vydání až po výslovném souhlasu); kompletní Release win-x64 v `artifacts/current/`; dokumentace
  (tento dokument, DATA_STORAGE, ROADMAP, INDEX); v ROADMAP budoucí Memoir – Calendar Integration a záměr
  SPB-V2-CLEANUP; v AGENTS.md pravidlo o závěrečném reportu v dokumentu etapy.

**Oprávnění:** průběžné commity a push výhradně na `feature/memoir` (schváleno 14. 12. 2026); úklid vlastních
výstupů `artifacts/mem01`, `artifacts/mem02` a `artifacts/local-release/publish-build` po dokončení schválen.

## Realizace MEM-03

- **Test verzí:** `Independent module versions and API compatibility` měl pevné hodnoty Shell 0.7.0 a Core 0.3.0,
  zastaralé od vydání ADX (`eeff2cc`: Shell 0.8.0, Core 0.4.0). Nově porovnává verzi sestavení
  (`ComponentVersion.Of`) s `<Version>` v csproj Shellu, Core, Contracts a Memoiru, nalezeným ve zdrojovém stromu nad
  sestavením testů (chybějící strom nebo `<Version>` test shodí). Ověřuje tak pravidlo jediného zdroje verze
  a skutečný nesoulad sestavení s csproj by odhalil; po změně verze ho není nutné přepisovat.
- **Zálohy a neuložené změny (rozbor kódu, beze změny produkčního kódu):** ruční záloha V2 (`SaveNotes`) a obnova
  V1 i V2 (`SaveDraftsAsync`) nejprve uloží rozpracované úpravy Memoiru; při chybě zápisu nezačnou a zobrazí pokyn.
  Plánované zálohy V1/V2 a ruční záloha V1 zachytí uložený `memoir.json` – úprava je běžně uložena do 0,8 s; při
  trvalé chybě zápisu ukazuje Memoir i Domů „Neuloženo – chyba zápisu“ a záloha obsahuje poslední uložený stav.
  Žádná zpráva zálohy netvrdí, že obsahuje neuložené změny. Přijato jako známé omezení (zadání MEM-03A).
- **Jiné vady bránící používání:** nenalezeny; produkční kód se v MEM-03 nemění.

## Stav předání MEM-03

| Blok | Stav |
| --- | --- |
| MEM-03A | Hotovo – test verzí srovnán, omezení zdokumentována, bez nalezených vad |
| MEM-03B | Hotovo – cílená kontrola podle schválené výjimky |
| MEM-03C | Kandidát připraven; verze, merge, tag a vydání čekají na Radimovo ověření a schválení |

**Nově provedené testy (Debug, `artifacts/mem03/build`):** sestavení všech komponent přes testovací projekt bez
chyb (122 s); `Independent module versions and API compatibility` 1/1 PASS (2 s); `--memoir` 14/14 PASS (29 s;
tři snímkovací testy běží jen se `--screenshots`, UI se v MEM-03 nezměnilo). Celkem ~31 s testů.

**Převzaté výsledky (produkční kód od `cef58f5` beze změny, mění se jen testy a dokumentace):** praktické scénáře
MEM-02 (vytvoření a editace, připnutí, editace z Domů, návrat do Memoiru, přepnutí layoutu, zavření záložky, restart,
data a formát), vizuální kontrola 4 rozložení × 2 motivy × 2 okna, izolovaný round trip Backup V2 včetně archivu bez
Memoiru, cílené regrese Shellu, Integration, kompozice, záloh (V1 i počet komponent) a RadimNexus – viz Stav předání
MEM-02.

**Neprovedeno / neověřeno:** úplná regrese (schválená výjimka), fyzické DPI nad 100 % (na tomto PC není k dispozici),
ruční práce s osobními daty. **Známá nestabilita:** `close button, middle click and drag & drop` (MEM-01, beze změny).
**Známá omezení:** viz MEM-02 a rozbor záloh výše; vlastní řazení nástěnky není implementováno (pořadí podle Memoiru);
downgrade – sestavení MEM-01 zahodí `pinned`, vydaný Shell 0.8.0 při uložení vynechá `appearance.notes` (nevydané
vývojové buildy se zpětně neřeší).

### Návrh verzí ke schválení (vůči `main` 03b8c06)

| Komponenta | Stará → navržená | Důvod |
| --- | --- | --- |
| Memoir | 0.1.0 (nevydán) → **0.1.0** | První vydání nového modulu |
| Shell | 0.8.0 → **0.9.0** | Nové funkce: modul Memoir, nástěnka na Domů, Nastavení jako záložka, Memoir v Backup V2; oprava Classic Grid |
| Core | 0.4.0 → **0.5.0** | Nová předvolba `HomeAppearance.Notes` (precedent: 0.4.0 za předvolby Domů) |
| Integration | 1.3.0 → **1.3.1** | Popis vzhledu Domů zmiňuje nástěnku (drobné rozšíření textu) |
| Backup | 1.3.0 → **1.3.1** | Nový identifikátor komponenty `Memoir`, engine beze změny |

Beze změny verze: Contracts, Restore, Storage, Controls a ostatní moduly (sdílená `VisualIdentity` jen přidává motiv
Notebook na konec výčtu a novou větev; jejich cesty se nemění).

**Navržené changelogy:**

- *Memoir 0.1.0:* „První vydání: poznámkové bloky, stránky, textové bloky a barevné lístky s formátováním,
  hledáním a automatickým ukládáním; připnutí poznámek na Domů; zálohování a obnova v Backup V2.“ (sloučí záznamy
  Nevydáno MEM-01 a MEM-02).
- *Shell 0.9.0:* „Modul Memoir. Volitelná nástěnka Připnuté poznámky na Domů ve všech čtyřech rozloženích
  (Nastavení › Vzhled). Nastavení se otevírá jako plnohodnotná záložka. Classic Grid skládá kategorie v řádcích se
  společným horním okrajem. Memoir je součástí záloh a obnovy V2 (a V1) včetně uložení rozpracovaných změn před
  ruční zálohou V2 a obnovou.“
- *Core 0.5.0:* „Předvolba zobrazení připnutých poznámek Memoiru na Domů (`appearance.notes`, výchozí vypnuto,
  nezapisuje se).“
- *Integration 1.3.1:* „Popis vzhledu Domů v náhledu zálohy uvádí zapnutou nástěnku připnutých poznámek.“
- *Backup 1.3.1:* „Identifikátor komponenty `Memoir` pro zálohy a obnovu.“

## Závěrečný report MEM-03 (14. 12. 2026)

- **Výsledek:** MEM-03A–C hotové. Commit `282002b` na `feature/memoir` (test verzí, dokumentace, ROADMAP, AGENTS.md),
  vzdálená větev ověřena přes `git ls-remote`. Produkční kód od `cef58f5` beze změny. Bez merge, tagu, vydání a změn verzí.
- **Kandidát:** kompletní Release win-x64 (framework-dependent, včetně závislostí a `XmlWorker\`) z `282002b`
  v `artifacts/current/RadimHub.Shell.exe` (38 s); před výměnou neběžel žádný proces RadimHubu ani XmlWorkeru,
  uživatelská data se nespouštěla. Druhý počítač potřebuje nové sestavení.
- **Testy – nově provedené:** sestavení všech komponent bez chyb (122 s), test verzí 1/1 PASS (2 s), Memoir 14/14 PASS
  (29 s). **Převzaté z MEM-02** (nezměněný produkční kód): praktické scénáře, vizuální kontrola, round trip V2 včetně
  archivu bez Memoiru, cílené regrese Shellu, Integration, kompozice, záloh V1/V2 a RadimNexus.
- **Neprovedeno:** úplná regrese (schválená výjimka), fyzické DPI nad 100 %, práce s osobními daty.
- **Úklid:** smazány schválené `artifacts/mem01`, `artifacts/mem02`, `artifacts/local-release/publish-build`;
  `artifacts/current` a uživatelská data nedotčeny. `artifacts/mem03` (testovací build MEM-03) ponechán.
- **GO/NO-GO:** **GO pro vydání podmíněně** – po Radimově osobním ověření kandidáta a schválení verzí z tabulky výše
  (Memoir 0.1.0, Shell 0.9.0, Core 0.5.0, Integration 1.3.1, Backup 1.3.1). Blokující vady nejsou známy.
- **Po schválení:** pouze finální verzování, changelogy, dokončení dokumentace, sestavení a autorizovaný
  commit/merge/push. Další vývoj (SPB-V2-CLEANUP, System Tray) se nezahajuje.

## Vydání (14. 12. 2026)

Radim 14. 12. 2026 schválil verze z návrhu MEM-03 a vydání se sloučením do `main`. Vydáno: **Memoir 0.1.0, Shell
0.9.0, Core 0.5.0, Integration 1.3.1, Backup 1.3.1**; changelogy podle navržených textů (Memoir sloučil záznamy
MEM-01 a MEM-02). Ostatní komponenty beze změny verze. Tagy se v projektu nepoužívají. Po změně verzí ověřeno
sestavení, test verzí (čte `<Version>` z csproj) a sada Memoiru; kompletní Release win-x64 z vydaného stavu
v `artifacts/current/RadimHub.Shell.exe`. Druhý počítač potřebuje nové sestavení. Další vývoj (SPB-V2-CLEANUP,
System Tray) se nezahajuje bez samostatného schválení.

## Navazující plány Memoiru (25. 12. 2026)

Po vydaném 0.1.0 a patchi 0.1.1 (artwork; funkce beze změny) jsou rozpracovány návrhy [0.2.0 Editor & Workspace](MEMOIR_0_2_0_PLAN.md), [0.3.0 Rich Content & Media](MEMOIR_0_3_0_PLAN.md), [0.4.0 Knowledge Management](MEMOIR_0_4_0_PLAN.md) a [0.5.0 Calendar Integration](MEMOIR_0_5_0_PLAN.md). Sdílené grafické podklady upravuje [RadimNexus Design Kit](RADIMNEXUS_DESIGN_KIT.md). Historické zadání MEM-01 až MEM-03 se nemění; nové etapy nezahájeny, vyžadují schválení rozsahu a rozpočtu podle AGENTS.md.
