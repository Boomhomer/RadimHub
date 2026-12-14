# Memoir RH-079 – etapa MEM-01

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
