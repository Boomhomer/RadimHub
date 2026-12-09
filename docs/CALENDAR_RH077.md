# Calendar RH-077 – Split Week/Day Workspace

Etapa RH-077 rozšiřuje existující modul Calendar (technické ID `Kalendar`, verze 0.4.0) o rozdělenou pracovní plochu týden/den a časované události. Tento dokument je dokumentem etapy podle [AGENTS.md](../AGENTS.md). Obsahuje schválené zadání, audit CAL-S0, návrh architektury k nezávislému review a stav předání.

## Stav předání

**CAL-S0 (technický audit) je dokončený a čeká na nezávislé review. CAL-S1 se zahájí až po schválení navržené architektury a otevřených rozhodnutí v kapitole 11.**

- **Výchozí stav:** `main` `a9342ab` (lokálně i na `origin` ověřeno `git ls-remote` 9. 12. 2026). Pracovní větev `feature/calendar-split-workspace` založená z něj. Existující stashe (`stash@{0}`, `stash@{1}` z větve `feature/xml-feed-explorer-ui`) zůstaly beze změny.
- **Dokončeno:** audit skutečného kódu datové vrstvy, zálohování, obnovy, konzumentů v Shellu a UI Calendaru; návrh časového modelu, migrace, UI architektury, testovací strategie a zpřesněný plán CAL-S1 až CAL-S4. Aktualizace stavu RH-077 v [ROADMAP](ROADMAP.md).
- **Rozpracováno:** nic.
- **Zbývá:** nezávislé review tohoto návrhu, rozhodnutí O1–O12 (kapitola 11), poté CAL-S1 až CAL-S4.
- **Změny v repozitáři:** jen dokumentace (`docs/CALENDAR_RH077.md`, `docs/ROADMAP.md`). Produktový kód, verze komponent ani datové formáty se nemění.
- **Testy:** žádné se nespouštěly. Blok mění jen dokumentaci, žádná cesta kódu se nemění (AGENTS.md, Rozsah testování). Výkonové a testovací údaje v auditu jsou **převzaté** z [KALENDAR.md](KALENDAR.md) (2. 12. 2026) a [SETTINGS_PROFILES_BACKUP.md](SETTINGS_PROFILES_BACKUP.md) (integrace SPB-07C), nikoli nově naměřené.
- **Neověřeno:** aktuální výsledek testovacích sad Calendaru na `main` `a9342ab`. Poslední evidovaný běh (SPB-07C) měl 3 selhání UI sady a hledání 1 123 ms nad limitem 1 000 ms. Doporučeno změřit výchozí stav na začátku CAL-S1.
- **Sestavení:** neprovádělo se, `artifacts/current` se neměnil. Na jiném počítači není kvůli CAL-S0 potřeba nové sestavení.
- **Souhlas:** commit a push CAL-S0 do `feature/calendar-split-workspace` (ne do `main`). Bez merge do `main`.
- **Doporučený další krok:** nezávislé review kapitol 4–8 a rozhodnutí O1–O12. Po schválení CAL-S1 začne změřením výchozího stavu testů na `a9342ab`.

## 1. Schválené produktové zadání

Závazným výchozím bodem je sekce [RH-077 v ROADMAP](ROADMAP.md#rh-077--calendar-split-weekday-workspace) (návrh 8. 12. 2026). Zahájení RH-077 schválil uživatel 9. 12. 2026, zatím jen blok CAL-S0.

**Shrnutí produktového zadání.** Rozšíření existujícího Calendaru, ne nový modul. Vlevo týden pondělí–neděle, vpravo detail vybraného dne se svislou časovou osou 00:00–24:00. Časované události se začátkem a koncem nebo začátkem a délkou, s minutovou přesností. Původní poznámky bez času a vícedenní poznámky zůstávají beze změny. Jeden autoritativní datový model. Zachovat rychlý zápis, rozpoznání druhu, data slovy, navigaci, hledání, přehled, kopírování týdne, ochranu rozepsaného textu, vrácení smazání, zálohy RH-050 a konzumenty bez UI (Domů, budoucí živé karty a InfoCenter).

**Zadání bloku CAL-S0 (9. 12. 2026).**

1. Příprava: ověřit lokální a vzdálený stav, založit `feature/calendar-split-workspace` z aktuálního `main`, zachovat stash a cizí změny, prostudovat AGENTS.md, ROADMAP (RH-077), KALENDAR.md, KALENDAR_KA.md, MODULE_DESIGN_GUIDELINES.md, SETTINGS_PROFILES_BACKUP.md a MODULE_VERSIONING.md.
2. Audit datové architektury ze skutečného kódu: CalendarNote, CalendarDocument, CalendarStore, CalendarBook, CalendarQueries, CalendarTransfer, KindDetector, KalendarModule. Model a invarianty, formát `calendar.json`, identita a pořadí, vícedenní poznámky, validace a bezpečné ukládání, externí změny, vrácení smazání, export/import, záloha a obnova, konzumenti mimo modul.
3. Návrh časovaných událostí: jediný autoritativní model, minutová přesnost, začátek+konec nebo začátek+délka bez dvou nezávislých rozporných hodnot, změna začátku zachová délku, kladný interval, jednoznačná hranice 24:00, pravidla pro lokální čas, letní/zimní čas a změnu časového pásma. Vícedenní časované události lze v prvním vydání odmítnout s vysvětlením. Posoudit alternativy a doporučit řešení.
4. Migrace a kompatibilita: verze schématu, zachování ID, pořadí, textů, druhů a rozsahů, ochranná kopie, validace před publikací, chování při selhání, ochrana nového formátu před starší aplikací, návrat ke staršímu sestavení bez tiché ztráty. Kompatibilita záloh RH-050, Merge/Replace, selektivní obnova, konflikty, starší zálohy. Bez závislosti na Backup V2.
5. Audit UI (KalendarWorkspace, DayRow, NoteEditor, SidebarControls, WeekText, DateText, KalendarPalette) a návrh modernizace: levý panel týden, pravý panel den s časovou osou, poměr 35:65, nastavitelný oddělovač, zapamatování preference, adaptivní chování, umístění sidebaru, geometrie bloků a překryvů oddělená od vykreslování a samostatně testovatelná. Designový standard RadimNexusu.
6. Editor a postupy: časované události v editoru a rychlém zápisu, vytvoření z volného místa osy, úprava a smazání z obou panelů nad týmž záznamem. RH-059, RH-060 a RH-062 posoudit, neimplementovat.
7. Výkon a testovací strategie: akceptační kritéria (5 000 poznámek, mnoho událostí v jednom dni, překryvy, krátké a hraniční intervaly, přepínání dní a týdnů, přelom roku, ukládání a obnova, minimální a široké okno, oba motivy, DPI 100–200 %).
8. Mimo rozsah: opakování, připomínky, externí synchronizace, pozvánky, drag and drop bloků, vícedenní časované události, projektový plánovač, Backup V2, ADX.
9. Výstup tento dokument, stav RH-077 v ROADMAP, commit a push do pracovní větve. Neměnit produktový kód, verze ani datové formáty, nesloučit do `main`. Výsledky předložit k nezávislému review.

## 2. Audit současného stavu

Audit vychází z kódu na `a9342ab`, nikoli jen z historické dokumentace. Kde se dokumentace a kód liší, platí kód.

### 2.1 Datový model a invarianty

[CalendarNote](../src/Modules/Kalendar/Data/CalendarNote.cs) je neměnný `record (Id, Sequence, Text, From, To, Kind)`:

| Údaj | Invariant (kód) |
| --- | --- |
| `Id` | `Guid`, nenulový, unikátní v dokumentu (`CalendarDocument.Create`). |
| `Sequence` | `long ≥ 1`, unikátní; pořadí zápisu. Úprava ani vrácení smazání ho nemění. |
| `Text` | Neprázdný, nejvýše 500 UTF-16 znaků, jednořádkový, bez okrajových mezer a řídicích znaků (`NoteRules.Problem`). Vstup čistí `NoteRules.Clean`. |
| `From`, `To` | `DateOnly`, `To ≥ From`, rozsah nejvýše 366 dní. Bez času a časového pásma. |
| `Kind` | `Volno`, `HomeOffice`, `Lekar`, `Jine`. |

[CalendarDocument](../src/Modules/Kalendar/Data/CalendarDocument.cs) je neměnný: `Notes` seřazené podle `Sequence` a `NextSequence > max(Sequence)`. Monotónní čítač se po smazání nesnižuje. `Create` validuje každou poznámku a celý dokument; každá operace (`With`, `Replace`, `Without`) vytváří nový dokument, takže neúspěšné uložení ponechá v paměti předchozí stav.

**Vícedenní poznámka** je uložená jednou s rozsahem `From–To`. `Covers(day)` a `Overlaps(first, last)` ji promítají do každého dne. UI ji vykresluje v každém dni s rozsahem, editor ji otevírá v hostitelském dni (`HostDay`).

**Pořadí zobrazení** v dni je pořadí `Sequence` (pořadí zápisu). `CalendarQueries.Upcoming` řadí podle prvního dne v okně a `Sequence`, `Search` podle `From` a `Sequence`.

### 2.2 Formát `calendar.json`

Schéma 1: kořen `schemaVersion`, `nextSequence`, `notes`; poznámka `id` (GUID „D“), `sequence`, `text`, `from`, `to` (`yyyy-MM-dd`), `kind` (`volno`, `homeOffice`, `lekar`, `jine`). UTF-8 s čitelnou češtinou, odsazený zápis. Čtení toleruje BOM.

Čtení je **striktní** ([CalendarDocument.cs:126](../src/Modules/Kalendar/Data/CalendarDocument.cs#L126), [:135](../src/Modules/Kalendar/Data/CalendarDocument.cs#L135)): jiné číslo schématu vyvolá `UnknownSchemaException`; neznámá, duplicitní (i lišící se velikostí písmen) nebo chybějící vlastnost, neplatný typ, datum nebo porušené pravidlo vyvolá `InvalidDataException`. Pro návrh je to zásadní: **starší sestavení každou novou vlastnost považuje za poškození a jiné schéma za novější verzi. V obou případech zápis zablokuje a soubor nepřepíše.**

### 2.3 Bezpečné ukládání a externí změny

[CalendarStore](../src/Modules/Kalendar/Data/CalendarStore.cs) zapisuje přes `RadimHub.Storage.DocumentFile`: dočasný soubor ve stejné složce, flush, kontrola revize SHA-256 načteného obsahu pod zámkem `calendar.json.write.lock` a atomické nahrazení. Při načtení:

- chybějící soubor → prázdný kalendář, zápis povolen;
- neznámé schéma → prázdný pohled, zápis trvale zablokovaný se zprávou o novější verzi;
- poškozený soubor nebo chyba čtení → prázdný pohled, zápis zablokovaný;
- externí změna nebo smazání zjištěné při zápisu (`DocumentChangedException`) → zápis zablokovaný do nového otevření;
- přechodná chyba I/O → jen aktuální změna selže.

Volitelná brána `enterWriter` (společná brána obnovy `RecoveryLifecycle.EnterWriter`) se získává před zámkem a nečeká. [CalendarBook](../src/Modules/Kalendar/Data/CalendarBook.cs) převezme nový dokument do paměti až po úspěšném uložení (`Commit`), při zmrazení kvůli obnově odmítne každou změnu. Chybové zprávy neobsahují text poznámek.

`DocumentFile.WriteMigration` už existuje (využívá ho Prism IC-B): před publikací zapíše a ověří přesnou kopii originálu do zvolené složky a teprve potom publikuje kandidáta pod kontrolou revize.

### 2.4 Vrácení smazání

`CalendarBook.Delete` uloží dokument bez poznámky a v paměti si 10 s pamatuje celou smazanou poznámku (`_deleted`). `Undo` ji vrátí se stejným ID i `Sequence` do **aktuálního** dokumentu (pozdější změny jiných poznámek zůstávají). Pokud poznámka s tímto ID mezitím existuje, vrácení odmítne. Stav není perzistentní a `Open()` ho zapomene. Protože se pamatuje celý záznam, nové údaje se vrátí automaticky, pokud budou součástí `CalendarNote`.

### 2.5 Export, záloha a obnova (RH-050)

[CalendarTransfer](../src/Modules/Kalendar/Data/CalendarTransfer.cs):

- **Čtení bez UI:** `CalendarTransfer.Read(directory)` odmítne přesměrovaná a nepodporovaná umístění (`LocalStoragePath`), nezakládá složku ani soubor a parsuje přes `CalendarDocument.FromJson`.
- **Záloha:** adaptér `BackupAdapter.Create(Kalendar, PayloadVersion = 1, …)` ([:34](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L34)) s DTO `CalendarPortable(NextSequence, Notes[])`, kde poznámka je `(Id, Sequence, Text, From, To, Kind)`. Serializace se zakázanými neznámými členy (`UnmappedMemberHandling.Disallow`). Adaptér používá jednoduchou variantu bez `MinimumPayloadVersion` a upgradu.
- **Obnova:** `CalendarRestoreTarget : DocumentRestoreTarget`, cíl `kalendar.calendar`. `Plan` nejdřív přečte místní dokument; neznámé schéma nebo poškození místního souboru obnovu odmítne pro Replace i Merge. Kandidát se před publikací validuje `FromJson`.
- **Replace** převezme dokument zálohy se shodnými ID, `Sequence` a `NextSequence`.
- **Merge** nic nemaže. Shodné ID se shodným obsahem se ponechá; rozdílný obsah je konflikt (`KeepLocal`, `UseIncoming` se zachováním místního pořadí, `CopyIncoming` s novým ID). Nové záznamy se připojí v původním relativním pořadí, obsazená pořadí se přečíslují a náhled to uvádí. Přetečení čítače plán odmítne.
- **Selektivní obnova:** komponenta `Kalendar` je samostatně volitelná v průvodci obnovou Shellu.

Chování Backup knihovny důležité pro návrh ([BackupFormat.cs:95–106](../src/RadimHub.Backup/BackupFormat.cs#L95-L106)):

- Payload s verzí, kterou adaptér nepodporuje, dostane stav `UnsupportedPayloadVersion`. Průvodce ho zobrazí jako „nepodporované schéma“ a nedovolí ho vybrat, ostatní komponenty zůstávají obnovitelné.
- Payload **podporované** verze, který neprojde validací (například neznámá vlastnost), vyvolá `InvalidDataException` pro **celý soubor zálohy**.
- `BackupEngine` při chybě čtení kterékoli komponenty ukončí celý export (`BackupExportException`, [BackupEngine.cs:67](../src/RadimHub.Backup/BackupEngine.cs#L67)), a to i u automatické zálohy.

### 2.6 Konzumenti dat Calendaru mimo modul

| Konzument | Použití | Dopad RH-077 |
| --- | --- | --- |
| `ShellComposition` + `HomeSources` | `CalendarTransfer.Read` na pozadí, bez otevření modulu | Čte nový formát automaticky (stejné sestavení). |
| `HomeDashboard.RefreshCalendarAsync` | `CalendarQueries.Upcoming(document, today)`, prvních 5 položek jako `CalendarEntry(From, To, Text, Kind)`; `UnknownSchemaException` zobrazí „Poznámky zapsala novější verze RadimNexusu“ | Pořadí přebírá z `Upcoming`. Čas se nezobrazí bez změny Shellu (rozhodnutí O10). |
| `HubComponents.KalendarComponentProvider` | Registrace zálohy a obnovy | Beze změny kódu Shellu; mění se jen adaptér a cíl v modulu. |
| `ShellComposition` (`ShellRestoreEditors`) | `KalendarModule.TryFreezeForRestore` před obnovou | Musí pokrýt editor v obou panelech. |
| `HubClock` | Jen `CzechCalendar` a `CzechNameDays` (statické tabulky) | Bez dopadu. |
| `ModuleIdentity`, `CalendarArtwork` | Vizuální identita | Bez dopadu. |
| Testy `RadimHub.Tests` | Domovská karta, záložky, scénáře záloh 18–22 | Regrese podle dotčených cest. |

Jiné moduly na data Calendaru nesahají. Modulové API (`IModule`, `ModuleContext`) se nemusí měnit.

### 2.7 Uživatelské rozhraní

- **KalendarWorkspace** (1 061 řádků) skládá vlevo sidebar 232 px (`ModuleLayoutTokens.SidebarWidth`) a vpravo pracovní sloupec: záhlaví týdne (název, rozsah, předchozí/Dnes/další, kopírování, hledání), pruh zpráv s tlačítkem Vrátit a obsah (`DaysPanel` se sedmi `DayRow`, nebo výsledky hledání místo dnů). Stará se o jediný sdílený `NoteEditor`, všechny zápisy (`TryCommit`), navigaci, hledání, kopírování, undo, zmrazení a ukončení. Časovač `_clock` (20 s) hlídá jen půlnoc.
- **Výběr dne neexistuje jako stav.** Zvýrazněný je dnešek (akcentní pruh). „Vybraný“ je jen prvek s fokusem; `ShowWeek(week, selected)` vybírá den jen pro malý měsíc.
- **DayRow** má záhlaví dne (název, datum, svátek, „most“, jmeniny) a pod sebou `NoteLine` pro každou poznámku. Výška roste bez omezení s počtem poznámek. Prvky se znovu používají kvůli výkonu (5 000 poznámek). Volné místo pod poznámkami otevře nový zápis.
- **NoteEditor** je vložený přímo do řádku dne: text, druh, „od“ (jen úprava), „do“. Pod šířkou 520/640 px se pole zalomí pod text. Ruční volba druhu blokuje rozpoznání. Enter uloží a připraví další zápis, Esc zruší, kliknutí jinam, změna týdne, návrat Domů a zavření záložky rozepsaný text uloží.
- **SidebarControls:** `MiniMonth` (tečky, ISO týdny, mosty, klávesnice), `NoteItem` (přehled 14 dní a výsledky hledání), `KindLegend`, `WrapLabel`.
- **WeekText** skládá prostý text týdne do schránky; **DateText** formáty a čtení dat včetně slov; **KalendarPalette** barvy a tvary značek druhů z `ModuleIdentity` a kontrast.
- **Motiv pracovní plochy** (`WorkspaceBackdrop`) kreslí do volného místa seznamu dnů s obsazenými oblastmi řádků.
- **Minimální okno Shellu** je 840 × 600 ([MainForm.cs:103](../src/RadimHub.Shell/MainForm.cs#L103)). Pracovní sloupec Calendaru má pak po odečtení sidebaru zhruba 590 px.
- **Preference rozložení** Calendar zatím nemá žádné, ani soubor nastavení. Synapse má poměrový dělič s pamětí (`ExplorerSplit`), Prism vlastní `PreviewSplitContainer`. Obojí je interní v daném modulu.

### 2.8 Testy a výkon (převzato)

`tests/RadimHub.Kalendar.Tests` je konzolový projekt bez balíčků se sadami: data (výchozí; `DataTests*`, `StorageTests`, `TransferTests`), `--ui` (skutečné okno, citlivé na ztrátu fokusu), `--restore` (záloha, obnova, zmrazení editoru), filtr `--only` a `--screenshots`. Měření s 5 000 poznámkami (2. 12. 2026): otevření 279–321 ms, změna týdne medián 62–80 ms (max 111), měsíc 140 ms, hledání 228–357 ms, uložení 401–457 ms. Limity testu: týden medián < 150 ms a max < 400 ms, měsíc < 300 ms, hledání a uložení < 1 s. Při integraci SPB-07C hledání jednou naměřilo 1 123 ms a dva UI testy rozložení selhávaly i na výchozím commitu. Aktuální stav na `a9342ab` není ověřený.

## 3. Architektonické a datové závislosti

| Závislost | Druh | Důsledek pro RH-077 |
| --- | --- | --- |
| Striktní `FromJson` a `UnknownSchemaException` | Ochrana dat | Nové vlastnosti vyžadují nové číslo schématu. Starší sestavení pak bezpečně zablokuje zápis místo tiché ztráty. |
| `CalendarStore` + `DocumentFile` (+ `WriteMigration`) | Sdílená knihovna Storage 1.0.0 | Stačí existující API, Storage se nemění. |
| `BackupAdapter` (payload verze, `MinimumPayloadVersion`, upgrade) | Backup 1.2.0 | Stačí existující přetížení s upgradem (používá ho Prism). Payload verze 2 je **povinná**, viz R2. |
| `DocumentRestoreTarget` | Restore 1.0.1 | Beze změny. Plán Calendaru musí respektovat `input.PayloadVersion`. |
| Shell (`HomeDashboard`, `HubComponents`, `ShellRestoreEditors`) | Konzument | Bez povinné změny. Volitelně čas v kartě Domů (O10). |
| `RadimHub.Controls` | Sdílené UI | Volitelně nový sdílený poměrový dělič (O7). |
| Contracts / `ModuleApi.Version` | Kontrakt | Beze změny. |
| Backup V2 (SPB-V2) | Budoucí formát | Žádná závislost. Payload Calendaru zůstane JSON objekt menší než stávající limity. |
| ADX (RH-072) | Budoucí kapitola | Žádná závislost. Adaptivní prahy jako lokální konstanty, aby je ADX mohl později sjednotit. |
| RH-059/060/062 | Budoucí požadavky Calendaru | API knihy a geometrie navrhnout tak, aby je bylo možné doplnit bez další změny schématu. |

## 4. Doporučený časový model

### 4.1 Posouzené alternativy

| Varianta | Popis | Hodnocení |
| --- | --- | --- |
| A. Samostatná kolekce událostí | Nový typ `CalendarEvent` vedle poznámek | **Zamítnuto.** Dvě evidence, dvojí pořadí, hledání, undo, záloha a konflikty. Odporuje požadavku jednoho autoritativního modelu. |
| B. Volitelný čas v `CalendarNote`: začátek + délka | `Start` (minuta dne) a `DurationMinutes`, konec se odvozuje | **Doporučeno.** |
| C. Volitelný čas: začátek + konec | `Start`, `End` jako „HH:mm“, délka se odvozuje | Přijatelné. Vyžaduje zvláštní hodnotu „24:00“ v úložišti a změna začátku musí konec stejně přepočítat. |
| D. Okamžiky `DateTimeOffset`/UTC | Absolutní začátek a konec | **Zamítnuto.** Osobní kalendář pracuje s časem na hodinách. Změna pásma by události posunula, letní čas komplikuje délku. Druhý zdroj data vedle `From`/`To`. |
| E. Lokální `DateTime` začátek a konec | Úplné časové údaje | **Zamítnuto.** Datum by bylo v záznamu dvakrát (`From` a začátek) a mohlo by se rozcházet. |

**Doporučení: varianta B.** Délka je jediný nezávislý údaj vedle začátku, takže konec a délka nemohou být v rozporu. Změna začátku přirozeně zachová délku. V úložišti není zvláštní token pro 24:00 (konec = 1 440 je jen odvozená hodnota). Model lze později rozšířit na vícedenní časované události (délka přes půlnoc a odvozené `To`), aniž by se měnil význam existujících polí.

### 4.2 Model

```
CalendarNote(Id, Sequence, Text, From, To, Kind, TimeSlot? Time = null [, string? Detail = null])
TimeSlot(int StartMinute, int DurationMinutes)   // EndMinute = StartMinute + DurationMinutes (odvozené)
```

- `Time == null` je původní poznámka bez času (celodenní nebo časově neurčená). Chování i serializace se nemění.
- Invarianty časované události: `0 ≤ StartMinute ≤ 1439`, `DurationMinutes ≥ 1`, `StartMinute + DurationMinutes ≤ 1440`, **`From == To`** (jednodenní).
- Vícedenní časovaná událost a událost přes půlnoc se v prvním vydání odmítnou zprávou: „Časovaná událost může zatím trvat jen v rámci jednoho dne (nejpozději do 24:00). Rozdělte ji na dva záznamy, nebo zrušte čas.“ Nic se tiše nezkracuje.
- Vícedenní poznámky bez času zůstávají beze změny včetně limitu 366 dní.
- Převod poznámky na časovanou je povolený jen u jednodenní poznámky; zrušení času je vždy povolené.
- Volitelné pole `Detail` posuzuje rozhodnutí O4.
- Kladný parametr s výchozí hodnotou zachová zdrojovou kompatibilitu volání `new CalendarNote(…)` v modulu, testech a Shellu.

### 4.3 Hranice 24:00 a zadávání

- Začátek je 00:00–23:59. Konec je 00:01–24:00; 24:00 je konec dne, nikoli 00:00 dne následujícího.
- V poli konce znamená „0:00“, „00:00“ i „24:00“ konec dne, pokud je začátek větší než 0. Událost 23:30–24:00 je platná, 23:30 + 60 min odmítnuta.
- Zobrazení konce 1 440 je „24:00“.
- Změna konce přepočte délku, změna délky přepočte konec, změna začátku zachová délku a posune konec. Pokud by posunutý konec přesáhl 24:00, editor zobrazí chybu, nic nezkracuje.
- Jen začátek bez konce a délky: použije se výchozí délka (O5).
- Formáty času jen s číslicemi 0–9 (stejné pravidlo jako K-A): `9`, `09`, `9:30`, `09:30`, `9.30`, `930`, `0930`. Délka: `90`, `90 min`, `1:30`, `1 h`, `1,5 h` a rychlé volby 15/30/60/90 min. Parser `TimeText` je čistě funkční a testovatelný bez UI.

### 4.4 Lokální čas, letní/zimní čas a časové pásmo

Časy jsou **„plovoucí“ časy na hodinách** (wall clock) bez časového pásma, stejně jako dnešní `DateOnly` data.

- **Ukládání:** minuta dne v místním čase, jak ji uživatel zadal. Žádný převod na UTC.
- **Délka** je rozdíl údajů na hodinách (nominální minuty), ne skutečně uplynulý čas. Ve dnech změny času se u události přes hranici změny může skutečná doba lišit o ±60 min. Je to zdokumentované a odpovídá papírovému kalendáři.
- **Časová osa** má vždy 24 nominálních hodin a stejnou výšku hodiny, i ve dnech změny času. Záhlaví takového dne ukazuje informaci, například „Změna času 2:00 → 3:00“ (jaro) nebo „3:00 → 2:00“ (podzim). Přechody se zjišťují z `TimeProvider.LocalTimeZone` (v produkci `TimeZoneInfo.Local`).
- **Neexistující a dvojznačné časy** (jarní 2:00–2:59, podzimní opakovaná hodina) se přijímají a ukládají tak, jak byly zadány. Editor může v takovém dni zobrazit nevýraznou informaci, uložení neblokuje.
- **Čára aktuálního času** odpovídá `TimeProvider.GetLocalNow()` (minuta dne). Na podzim se ve 3:00 vrátí o hodinu zpět; je to správné zobrazení času na hodinách.
- **Změna časového pásma** události neposouvá. Dnešek a čára aktuálního času se řídí novým místním časem. `TimeZoneInfo.Local` je v .NET v mezipaměti, takže změna pásma za běhu se projeví po restartu aplikace (nebo po `TimeZoneInfo.ClearCachedData`, což je globální zásah do procesu). První vydání to jen zdokumentuje.

### 4.5 Identita, pořadí a dotazy

- Časovaná událost je `CalendarNote`: stejné ID, stejný čítač `Sequence`, stejné druhy, undo, hledání, záloha a konflikty.
- `Sequence` dál znamená pořadí zápisu a nemění se. Pořadí zobrazení v dni se odvozuje: nejdřív záznamy bez času podle `Sequence` (dnešní chování), pak časované podle začátku, konce a `Sequence`. Pro data bez časů je tedy zobrazení beze změny.
- Nová čistá funkce `CalendarQueries.Agenda(document, day)` vrací uspořádané záznamy dne. Používají ji levý i pravý panel, `WeekText`, přehled a v budoucnu InfoCenter nebo živé karty, aby pořadí mělo jediný zdroj.
- `Upcoming` a `Search` se rozšíří o čas jako druhý klíč řazení. Bez časovaných záznamů dávají stejné výsledky jako dnes. Domovská obrazovka dostane chronologické pořadí bez změny kódu Shellu.
- `KindDetector` se nemění. Automatické rozpoznání času z textu poznámky (například „9:00 porada“) se **nezavádí**: vytvářelo by vymyšlené časy, což zadání zakazuje. Případně jako samostatný budoucí požadavek.

## 5. Migrace a zálohovací kompatibilita

### 5.1 Verze schématu odvozená z obsahu (doporučeno, O2)

- `CalendarDocument.CurrentSchema` se zvýší na 2. Čtečka přijme schéma 1 i 2.
- **Zapisovač zapíše schéma 1, pokud žádný záznam nepoužívá nové údaje**, a to bajtově shodně s dnešním výstupem. Schéma 2 zapíše jen tehdy, když existuje aspoň jedna časovaná událost (případně detail, O4).
- Důsledek: kdo nové sestavení nainstaluje, ale časované události nepoužije, má soubor plně čitelný starším sestavením. To je důležité při postupné aktualizaci více počítačů. Po smazání poslední časované události se soubor vrátí na schéma 1.
- Načtení souboru schématu 1 ho nikdy nepřepíše. Neexistuje automatická migrace existujících dat; přechod na schéma 2 nastane jen uživatelovým uložením časované události (nebo jejím vrácením undo či obnovou).

Formát schématu 2 (navíc oproti schématu 1):

```json
{ "id": "…", "sequence": 12, "text": "Porada", "from": "2026-12-14", "to": "2026-12-14", "kind": "jine",
  "start": "09:00", "durationMinutes": 90 }
```

- `start` a `durationMinutes` jsou buď obě, nebo žádná. `start` je `HH:mm` 00:00–23:59, `durationMinutes` celé číslo podle invariantů 4.2.
- Kořen se nemění. Striktnost zůstává: v schématu 1 jsou nové vlastnosti chybou, ve schématu 2 jsou povolené jen uvedené volitelné skupiny.
- Odmítne se: samotný `start` nebo `durationMinutes`, neplatný čas, `durationMinutes ≤ 0`, přesah přes 24:00, časovaná událost s `from ≠ to`, neznámá vlastnost.

### 5.2 Ochranná kopie a publikace (O3)

- Při **prvním** přechodu souboru ze schématu 1 na 2 se místo `DocumentFile.Write` použije existující `DocumentFile.WriteMigration` do `Modules\Kalendar\migration\` (stejná konvence jako Prism). Ten zapíše a ověří přesnou kopii originálu a teprve potom publikuje kandidáta pod kontrolou revize. Kopie obsahuje soukromá data a patří mezi provozní artefakty podle [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md).
- Další přechody 1 → 2 (po smazání poslední události a vytvoření nové) kopii nevytvářejí, pokud ve složce už je; kopie se tak nehromadí. Retence kopií zůstává evidovaným dluhem RH-050.
- **Validace před publikací:** kandidát se serializuje, znovu načte přes `FromJson` a porovná s dokumentem v paměti. Teprve pak se publikuje. Po publikaci se přečte zpět a porovná s kandidátem (vzor Prismu IC-B).
- **Selhání:** chyba před publikací nechá původní soubor beze změny, `CalendarBook` ponechá předchozí dokument v paměti a editor text (dnešní chování). Externí změna během přechodu se nepřepíše a zablokuje zápis jako dnes. Chyba kontroly po zápisu zablokuje zápis s odkazem na kopii a nic automaticky neobnovuje.

### 5.3 Ochrana před starší aplikací a návrat

| Situace se starším sestavením (Calendar ≤ 0.4.0) | Chování (ověřeno v kódu) |
| --- | --- |
| Otevře `calendar.json` se schématem 2 | `UnknownSchemaException` → prázdný pohled a zpráva o neznámém schématu; zápis zablokovaný, soubor nedotčený. |
| Domovská obrazovka | „Poznámky zapsala novější verze RadimNexusu.“ |
| Ruční obnova staré zálohy přes soubor schématu 2 | `Plan` nepřečte místní dokument a obnovu Calendaru odmítne (Replace i Merge). |
| Záloha (ruční i automatická) | Čtení Calendaru selže a **celý běh zálohy skončí chybou** (R1). Data se nemění. |
| Obnova zálohy vytvořené novým sestavením | Komponenta Calendar „nepodporované schéma“, ostatní komponenty lze obnovit. |
| Soubor schématu 1 zapsaný novým sestavením | Plně čitelný a zapisovatelný. |

**Návrat ke staršímu sestavení bez tiché ztráty:** (1) V novém sestavení zrušit čas nebo smazat časované události; soubor se vrátí na schéma 1 a starší sestavení ho otevře. (2) Nebo použít ochrannou kopii z `migration\` (bez změn provedených po přechodu). Starší sestavení samo nikdy časované údaje neodstraní, protože soubor schématu 2 vůbec neupraví. Doporučení pro více počítačů: aktualizovat všechny počítače dřív, než se začnou používat časované události.

### 5.4 Zálohy RH-050

- **Payload verze 2 je povinná.** Pokud by payload zůstal ve verzi 1 s novými vlastnostmi, starší sestavení by ho považovalo za podporovaný a neplatný a odmítlo by **celý soubor zálohy** včetně ostatních komponent (2.5). S verzí 2 ho jen označí jako nepodporovaný.
- Adaptér přejde na existující přetížení `BackupAdapter.Create(…, minimumPayloadVersion: 1, upgrade)`. DTO `CalendarPortableNote` dostane volitelné `Start` (`string?`) a `DurationMinutes` (`int?`), případně `Detail`. Upgrade 1 → 2 je identita (chybějící volitelné členy jsou `null`). Statická verze payloadu znamená, že každá nová záloha je verze 2 i bez časovaných událostí. Proměnná verze podle obsahu by vyžadovala změnu knihovny Backup, a to nedoporučuji.
- **Cíl obnovy** musí číst `input.PayloadVersion` a použít stejný upgrade jako adaptér. Dnes `CalendarRestoreTarget.Plan` deserializuje payload bez ohledu na verzi ([CalendarTransfer.cs:171](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L171)).
- **Merge:** `SameContent` ([:149](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L149)) a větev `UseIncoming` ([:107](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L107)) porovnávají a přebírají jen text, data a druh. Musí zahrnout `Time` (a `Detail`), jinak by se rozdílný čas tiše vyhodnotil jako shoda nebo by se při převzetí ztratil. Popis změny v náhledu (`Describe`) doplní čas.
- **Starší záloha (payload 1)** do dokumentu s událostmi: Replace nahradí dokument (události zmizí, náhled je uvádí jako odebrané nebo změněné). Merge vyhodnotí místní časovanou poznámku a zálohovanou bez času se stejným ID jako konflikt; nic se neztratí bez volby uživatele.
- **Selektivní obnova** a výběr komponent se nemění. Kandidát obnovy se zapíše přes `ToJson`, tedy podle pravidla 5.1 (schéma 1 bez událostí).
- **Automatické zálohy** nového sestavení obsahují payload 2. Ochranné kopie obnovy (`VerifiedRecoveryCopy`) jsou bajtové a schéma nijak neovlivňuje.
- **Preference rozložení** (O6): samostatný `Modules\Kalendar\workspace.json` (vlastní schéma 1, `firstPercent`, případně režim úzkého okna), oddělený od `calendar.json`, aby změna poměru panelů nikdy nezvedla schéma dat. Do payloadu 2 se přidá volitelný objekt `workspace` a druhý cíl obnovy `kalendar.workspace` (stejný vzor jako dva cíle Shellu). Replace převezme hodnotu zálohy, Merge ponechá místní hodnotu, chybějící údaj nic nemění. Poškozený `workspace.json` se ignoruje (výchozí hodnoty), v té relaci se nepřepíše a data neblokuje.
- Backup V2 není potřeba. Velikost payloadu roste řádově o desítky bajtů na událost.

## 6. UI architektura a pracovní postupy

### 6.1 Uspořádání

```
┌ sidebar 232 px ┬ záhlaví týdne: Týden 51 · 14.–20. 12. 2026  ‹ Dnes ›  ⧉  [hledat]  [Týden|Den]* ┐
│ Dnes má svátek │ pruh zpráv (chyba, Vrátit)                                                         │
│ malý měsíc     ├──────── levý panel 35 % ───────┬┬──────────── pravý panel 65 % ──────────────────┤
│ Příštích 14 dní│ Po 14. 12.  ▸ Volno – text     ││ Úterý 15. prosince 2026 · jmeniny · Dnes  [+ Událost] │
│ …              │ Út 15. 12.  ▸ 09:00 Porada  ◀ vybraný │ Celý den: ▸ Home office – …   [+ Poznámka] │
│ legenda        │   … +3 další                   ││ 07 ─────────────────────────────────────────── │
│                │ St 16. 12. …                   ││ 08 ─────────────────────────────────────────── │
│                │ …                              ││ 09 ┌Porada 09:00–10:30┐┌Lékař 09:30–09:45┐      │
│                │ Ne 20. 12.        (motiv)      ││ 14 ━━━━━━ nyní 14:32 ━━━━━━━━━━━━━━━━━━━━━━━━ │
└────────────────┴────────────────────────────────┴┴────────────────────────────────────────────────┘
* přepínač jen v úzkém režimu
```

- **Sidebar** zůstává beze změny (malý měsíc, přehled 14 dní, legenda, 232 px podle standardu). Je to hlavní navigace a sbalení by odporovalo standardu modulů se sidebarem. Šířku pro rozdělení získáme z pracovního sloupce.
- **Záhlaví týdne** se roztáhne přes oba panely; navigace, kopírování a hledání zůstávají na místě.
- **Levý panel** je stávající `DaysPanel` s `DayRow`. Nové prvky: stav vybraného dne (podklad `KalendarPalette.Selected`, tenký akcentní rám, `AccessibleStates.Selected`), odlišný od dneška (akcentní pruh a textový štítek „dnes“, tedy ne jen barvou). Časované položky mají krátký čas `09:00` před textem. V rozděleném režimu kompaktní souhrn (O8, doporučeno nejvýše 5 položek ve všední den a „+N dalších“, které vybere den); v úzkém režimu plný seznam jako dnes.
- **Pravý panel (nový `DayPanel`):** záhlaví dne (název, datum, svátek, most, jmeniny, informace o změně času, štítek Dnes, akce „+ Událost“ a „+ Poznámka“, u dneška „Nyní“), oblast celodenních a časově neurčených záznamů (stejné `NoteLine`) a posuvná časová osa.
- **Časová osa:** výška hodiny 48 logických px (15 min = 12 px při 96 DPI), hodinové popisky a linky, jemné linky po 30 min. Výchozí pozice 07:00, u dneška hodina před aktuálním časem; přepnutí dne pozici zachová. Čára aktuálního času jen u dneška, aktualizovaná existujícím časovačem `_clock` a jen při viditelném dnešním dni (invaliduje se jen pás čáry).
- **Bloky událostí** podle skutečného začátku a délky: levý pruh v barvě druhu se značkou tvaru, neutrální zvýšený podklad, text v barvě `Text`, čas „09:00–10:30“, název; delší text v tooltipu a přístupném názvu. Krátká událost má minimální vizuální výšku (jeden řádek textu, asi 22 px), ale skutečný interval je vyznačen přesně plnou částí pruhu a prodloužení je odlišené (jen obrys). Interval se tak neprodlužuje klamně.
- **Překryvy** se zobrazují vedle sebe ve sloupcích. Nad limit sloupců se zbytek shrne do štítku „+N“, který otevře seznam. Přístupný název uvádí „souběžně s N“. Překryv je informativní, ne chyba.
- **Motiv pracovní plochy** zůstává na levém panelu ve volném místě pod víkendem. Časová osa má posuvník, a proto ho podle pravidel `WorkspaceBackdrop` nekreslí.

### 6.2 Dělič, preference a adaptivita

- Dělič s poměrem (výchozí 35 %, rozsah například 25–60 %), minima levého panelu 300 logických px a pravého 420 px, šířka 7 px, přepočet při DPI a změně velikosti. Poměr se zapamatuje jen po skutečném přetažení uživatelem (vzor `ExplorerSplit`) a uloží do `workspace.json` (O6).
- Implementace (O7): doporučuji přidat aditivní sdílený `RatioSplitContainer` do `RadimHub.Controls` (MINOR Controls). Synapse ani Prism se nemění, později na něj mohou přejít. Alternativa je lokální kopie v Calendaru, ale ROADMAP vyžaduje nerozšiřovat paralelní implementace.
- **Rozdělený režim**, pokud pracovní sloupec má aspoň 300 + 7 + 420 + okraje ≈ 760 logických px (okno přibližně od 1 030 px). Typická šířka 1 280 px dá zhruba 360/670 px, Full HD 585/1 085 px.
- **Úzký režim** pod prahem, včetně minimálního okna 840 × 600: jediný panel s přepínačem „Týden | Den“ v záhlaví (O11). Týden se chová přesně jako dnes, Den ukáže pravý panel pro vybraný den. Výběr dne zůstává při přepínání zachovaný. Hysterezí (například 24 px) se zabrání kmitání na hranici.
- Prahy jsou lokální konstanty, aby je ADX mohl později sjednotit, bez závislosti na ADX.

### 6.3 Geometrie bloků oddělená od vykreslování

Nová čistá třída `TimelineLayout` (bez WinForms a `System.Drawing`, celočíselné minuty), testovaná v datové sadě:

- **Vstup:** položky `(Id, Sequence, StartMinute, EndMinute)`, minimální vizuální délka v minutách (z výšky řádku a měřítka), maximální počet sloupců.
- **Algoritmus:** seřadit podle začátku, delší dřív, pak `Sequence`. Vizuální konec = `max(konec, začátek + minimum)`, při přesahu přes 1 440 se vizuální začátek posune nahoru. Shluky tranzitivně se překrývajících vizuálních intervalů. Hrany se dotýkají bez překryvu (konec = začátek dalšího není překryv). Ve shluku hladové přiřazení prvního volného sloupce, šířka = 1/počet sloupců shluku, rozšíření doprava do volných sousedních sloupců. Nad limit sloupců položky skryté a počet pro „+N“. Deterministické (stabilní rozhodování podle `Sequence`), O(n log n + n·k).
- **Výstup:** sloupec, rozpětí, počet sloupců shluku, skutečný a vizuální začátek a konec, příznak skrytí; plus převod minuty ↔ y a přichycení na 15 min pro vytvoření z volného místa (a v budoucnu RH-062).
- **Vykreslení:** mřížka a čára času jako jeden kreslený prvek s ořezem na neplatnou oblast; bloky jako znovupoužívané lehké prvky `EventBlock` (vzor `NoteLine`), které přinášejí fokus, tooltip, místní nabídku a přístupnost bez vlastního stromu `AccessibleObject`. Pro 200 událostí v dni je pool dostatečný (měřit v CAL-S2).

### 6.4 Editor a pracovní postupy

- **Jeden sdílený `NoteEditor`** zůstává. Rozšíří se o pole „Začátek“, „Konec“ a „Délka“ (viditelná u časovaného záznamu, přepínač „Čas“), případně „Podrobnosti“ (O4). Editor může být hostovaný v `DayRow` nebo v `DayPanel`; protože je to jedna instance, přesun mezi hostiteli zachová rozepsaný text a stávající `TryCommit`, `PrepareClose`, `TryFreezeForRestore`, uložení při kliknutí jinam a nabídka kopie fungují beze změny logiky.
- **Umístění (O9, doporučeno):** rychlý zápis poznámky bez času zůstává inline v levém dni (klik do volného místa, text, Enter, pokračování dalším zápisem). Časované události se zapisují a upravují v pravém panelu. Inline editor vlevo má akci „Přidat čas“, která přesune rozepsaný zápis do pravého panelu s časovými poli. V úzkém režimu se editor chová jako dnes a časová pole zobrazí v režimu Den.
- **Vytvoření z osy:** dvojklik (nebo Enter na zaměřeném volném slotu) do volného místa vytvoří editor s předvyplněným dnem a začátkem přichyceným na 15 min, délka podle O5. Také tlačítko „+ Událost“ a klávesová zkratka (ověřit kolize se Shellem v CAL-S3).
- **Úprava a smazání z obou panelů** pracují s `CalendarBook` nad stejným ID. Po každé změně se oba panely překreslí ze stejného `Document`. Fokus se obnoví v panelu, ze kterého akce vyšla, a druhý panel zvýrazní stejný záznam.
- **Výběr dne** myší i klávesnicí: fokus dne nebo poznámky vlevo nastaví vybraný den a okamžitě aktualizuje pravý panel. F6 přepíná oblasti (sidebar, týden, den). V časové ose šipky nahoru a dolů procházejí události chronologicky, Enter upraví, Delete smaže, Shift+F10 otevře nabídku.
- **Zachované funkce:** rozpoznání druhu (jen u nového záznamu bez ruční volby), ruční druh, data slovy v polích „od/do“, navigace týdnem a malým měsícem (vybere den), hledání (výsledky nahradí levý panel; otevření výsledku vybere den a zaměří záznam v obou panelech), přehled 14 dní s časem („dnes 09:00“), kopírování týdne (časované položky „09:00–10:30 Jiné – text“ v pořadí `Agenda`), ochrana rozepsaného textu, vrácení smazání včetně času.
- **Validace v editoru:** stávající pravidla textu a dat plus 4.2 a 4.3. Chyba zvýrazní konkrétní pole (`InvalidInput`) a zobrazí text v pruhu zpráv; text poznámky se do zpráv nedostane.

### 6.5 Budoucí kompatibilita RH-059, RH-060, RH-062

- **RH-059 (přesun a duplikace přes nabídku):** přesun je `Update` se změněným datem při zachování času, duplikace je `Add` s novým ID a `Sequence` a stejným časem. Doporučuji v CAL-S1 sjednotit API knihy na jeden návrh záznamu (`NoteDraft`: text, data, druh, čas, detail), aby obě akce šly doplnit bez změny modelu. Položky nabídky se nepřidávají.
- **RH-060 (vrácení úpravy):** model s rovností záznamů (`record` včetně `TimeSlot`) umožní obecný záznam „před/po“ se stejnou ochranou jako vrácení smazání (vrátit jen tehdy, když aktuální stav odpovídá stavu „po“). V CAL-S1 jen zachovat oddělení undo od UI; neimplementovat.
- **RH-062 (přetažení a našeptávání):** převod y ↔ minuta a přichycení v `TimelineLayout` jsou připravené pro budoucí drag and drop. Našeptávání se modelu netýká. Drag and drop zůstává mimo rozsah.

## 7. Rizika a jejich řešení

| # | Riziko | Dopad | Řešení |
| --- | --- | --- | --- |
| R1 | Starší sestavení se souborem schématu 2: prázdný pohled, zablokovaný zápis, selhání celé zálohy | Střední (bez ztráty dat, ale matoucí) | Schéma podle obsahu (5.1), dokumentace, test se starším sestavením v CAL-S4, doporučení aktualizovat všechny PC. |
| R2 | Payload v1 s novými poli by ve starším sestavení odmítl celý soubor zálohy | Vysoký | Povinný payload 2 s upgradem z 1 (5.4). |
| R3 | Plán obnovy ignoruje verzi payloadu | Střední | Číst `PayloadVersion` a aplikovat upgrade; test v1 i v2. |
| R4 | Merge porovnává jen text, data a druh → tichá ztráta času | Vysoký | Rozšířit `SameContent`, `UseIncoming` a `Describe`; testy konfliktu času. |
| R5 | Chybná geometrie překryvů a krátkých událostí | Střední | Čistý `TimelineLayout` s tabulkovými testy a deterministickým pořadím. |
| R6 | Nedostatek místa v minimálním okně | Střední | Úzký režim s přepínačem Týden/Den, prahy s hysterezí, snímky. |
| R7 | Výkon: prvky na každou poznámku a blok | Střední | Pooling (jako dnes), kompaktní souhrn vlevo, limit sloupců, měření. |
| R8 | Sdílený editor ve dvou hostitelích: ztráta textu nebo fokusu | Vysoký | Jedna instance, jedna cesta uložení; UI testy zavření, zmrazení, kliknutí jinam a změny týdne v obou hostitelích. |
| R9 | Nejasná sémantika času (DST, pásmo) | Střední | Plovoucí čas (4.4), testy s pásmem Europe/Prague a dny 29. 3. a 25. 10. 2026. |
| R10 | Skryté předpoklady konzumentů o pořadí (Domů) | Nízký | `Agenda`/`Upcoming` beze změny pro data bez času; cílený test Shellu. |
| R11 | Složitější striktní parser s volitelnými skupinami | Střední | Vyčerpávající testy poškozených variant schématu 2 a bajtová shoda schématu 1. |
| R12 | Nestabilní UI testy závislé na fokusu | Nízký | Spouštět bez práce na počítači, selhání v nezměněném kódu opakovat (evidováno v K-A). |
| R13 | Hledání blízko limitu 1 s (jednou 1 123 ms) | Nízký–střední | Změřit výchozí stav v CAL-S1; případný `Detail` v hledání měřit; mezipaměť složeného textu jen při doložené potřebě. |
| R14 | Hromadění ochranných kopií se soukromými daty | Nízký | Kopie jen při prvním přechodu (O3), dokumentace v RECOVERY_OPERATIONS. |
| R15 | Pozdější ADX změní tokeny rozložení | Nízký | Lokální konstanty, žádná závislost. |
| R16 | Rozepsaný text v inline editoru při přesunu do pravého panelu | Střední | Přesun hostitele bez `End()`; test, že se koncept neztratí ani nevytvoří dvakrát. |

## 8. Testovací strategie

Rozsah podle [AGENTS.md](../AGENTS.md): cílené testy podle změněných cest; kompletní regresní sada až před vydáním. Na začátku CAL-S1 jednorázově změřit výchozí stav Calendaru na `a9342ab` (data, `--restore`, `--ui`), aby se dala odlišit dřívější selhání.

### 8.1 Akceptační kritéria

| Oblast | Kritérium |
| --- | --- |
| 5 000 záznamů (z toho 1 500 časovaných) | Otevření < 1 s; změna týdne medián < 150 ms a max < 400 ms včetně pravého panelu; přepnutí vybraného dne medián < 50 ms a max < 150 ms; hledání < 1 s; uložení < 1 s; měsíc < 300 ms. |
| Mnoho událostí v dni | 200 událostí: `TimelineLayout` < 5 ms; vykreslení dne < 150 ms; plynulé posouvání bez nového vytváření prvků. |
| Překryvy | Deterministické umístění: vnořené, řetězové, shodný začátek, dotyk hran (bez překryvu), 50 současných událostí s „+N“. Bloky se vizuálně nepřekrývají a žádný není skrytý bez indikace. |
| Krátké a hraniční intervaly | 1, 5 a 14 min; 00:00–00:01; 23:59–24:00; 00:00–24:00; odmítnutí 23:30 + 60 min, 0 min, začátku 24:00; „0:00“ v konci jako 24:00. Skutečný interval vyznačený přesně na pixely při 100–200 %. |
| Přepínání dní a týdnů | Výběr myší, šipkami, malým měsícem, výsledkem hledání a přehledem; „Dnes“ vybere dnešek; změna týdne zachová den v týdnu podle stávajících pravidel `ShowWeek`. |
| Přelom roku | Týden 53/2026 → týden 1/2027, události 31. 12. a 1. 1., kopírování týdne přes přelom, půlnoc 31. 12. s čárou času. |
| Letní a zimní čas | 29. 3. a 25. 10. 2026 v pásmu Europe/Prague: informace v záhlaví, nominální geometrie, ukládání beze změny. |
| Bezpečné ukládání | Schéma 1 bez časovaných záznamů bajtově shodné se stávajícím výstupem; round-trip schématu 2; poškozené varianty schématu 2; přechod 1 → 2 vytvoří ověřenou kopii jednou; selhání před a po zápisu; externí změna během přechodu; návrat na schéma 1. |
| Záloha a obnova | Payload 2; obnova payloadu 1 i 2; Replace a Merge; konflikt rozdílného času; `UseIncoming` a `CopyIncoming` s časem; přečíslování; selektivní obnova; starší adaptér (simulovaný adaptérem payloadu 1) označí Calendar jako nepodporovaný a ostatní komponenty zůstanou obnovitelné; `workspace` cíl. |
| Kompatibilita se starším sestavením | CAL-S4: sestavení 0.4.0 z `a9342ab` nad izolovanou datovou složkou otevře soubor schématu 2 se zprávou a bez přepsání; obnova staré zálohy přes něj je odmítnuta. |
| Okno | Minimální okno 840 × 600 (úzký režim), 1 280 × 800, 1 920 × 1 080 a široké 2 560 px; hystereze prahu; zapamatování poměru po restartu. |
| Motivy | Světlý i tmavý: text bloků ≥ 4,5 : 1 proti skutečnému podkladu (i vybraný a pod myší), čára času a pruhy druhů ≥ 3 : 1; dnešek a vybraný den rozlišitelné i bez barvy. |
| DPI | 100, 125, 150 a 200 % vykreslením (výška hodiny, minimální blok, popisky bez ořezu), plus ruční ověření uživatelem v reálném okně. |
| Klávesnice a čtečka | F6 mezi oblastmi, výběr dne, procházení bloků, Enter, Delete, Shift+F10, přístupné názvy bloků s časem, druhem a souběžností. |
| Ochrana textu | Zavření záložky, zavření aplikace, zmrazení kvůli obnově, kliknutí jinam, změna týdne a dne s rozepsaným textem v obou hostitelích editoru. |

### 8.2 Rozsah testů podle bloků

- **CAL-S1:** nové datové testy (model, parser, schéma 1/2, přechod, `Agenda`, `TimeText`); datová sada Calendaru celá (mění se `CalendarNote`, `CalendarDocument`, `CalendarTransfer`); `--restore` celá; `RadimHub.Tests` cíleně scénáře záloh s Kalendářem (18–22) a domovská karta; `RadimHub.Restore.Tests` jen sestavit (Restore se nemění). Sestavit všechny konzumenty (Shell). UI se nemění, vizuální kontrola odpadá.
- **CAL-S2:** testy `TimelineLayout` v datové sadě, nové UI testy rozložení a výběru, celá `--ui` (mění se rozložení pracovní plochy), vizuální kontrola obou motivů, malého i širokého okna a DPI. Pokud se přidá dělič do Controls: sestavení všech konzumentů a cílený test nové třídy, UI ostatních modulů ne (aditivní změna).
- **CAL-S3:** UI testy editoru, vytvoření z osy, úprav z obou panelů, hledání, přehledu a kopírování; celá `--ui` a `--restore`; při změně Shellu (O10) cílené testy domovské obrazovky a test verzí.
- **CAL-S4:** výkonové scénáře 8.1, test kompatibility se starším sestavením, kompletní regresní sada RadimHubu před vydáním, snímky do `artifacts/`.

## 9. Zpřesněný plán CAL-S1 až CAL-S4

Každý blok končí ověřením, commitem a pushem do `feature/calendar-split-workspace` (po udělení souhlasu pro daný blok) a aktualizací Stavu předání. Po každém bloku zůstává aplikace funkční: CAL-S1 nemá UI pro časy, takže soubory zůstávají ve schématu 1.

| Blok | Rozsah | Výstup |
| --- | --- | --- |
| **CAL-S1** – Data a kompatibilita | Výchozí měření testů; `TimeSlot`, invarianty a zprávy v `NoteRules`; `CalendarNote` s volitelným časem (a `Detail` podle O4); `CalendarDocument` schéma 2 se zápisem podle obsahu a striktním čtením; přechod 1 → 2 přes `WriteMigration` s validací před i po publikaci; `CalendarBook` s návrhem záznamu (`NoteDraft`) a undo s časem; `CalendarQueries.Agenda`, řazení `Upcoming`/`Search`; payload 2, upgrade, plán obnovy s verzí, `SameContent`/`UseIncoming`/`Describe`; `TimeText` parser; `workspace.json` a cíl obnovy (O6); dokumentace formátu (DATA_STORAGE, RECOVERY_OPERATIONS). | Datová vrstva hotová a otestovaná, UI beze změny. |
| **CAL-S2** – Rozdělená plocha a časová osa | `TimelineLayout`; stav vybraného dne; dělič (O7) s pamětí poměru; úzký režim; `DayPanel` se záhlavím, oblastí celodenních záznamů, osou, bloky, překryvy, „+N“, čarou času a informací o změně času; kompaktní levý panel (O8); klávesnice F6 a čtečka; motivy, DPI a backdrop. Bloky jen k zobrazení, akce z nich otevírají stávající cesty. | Rozdělená pracovní plocha zobrazuje existující i testovací časované záznamy. |
| **CAL-S3** – Editor a postupy | Časová pole v `NoteEditor`, přepočty délky a konce, přesun editoru mezi hostiteli (O9); vytvoření z volného místa osy a tlačítky; úprava, smazání, undo a místní nabídka z obou panelů; hledání, přehled, kopírování týdne a malý měsíc s výběrem dne; případně čas na domovské kartě (O10). | Uživatel může časované události vytvářet a upravovat; od tohoto bloku vzniká schéma 2. |
| **CAL-S4** – Kvalifikace a vydání | Výkon (8.1), kompatibilita se starším sestavením, kompletní regrese, vizuální kontrola obou motivů, oken a DPI, aktualizace KALENDAR.md (návod), MODULE_VERSIONING, ROADMAP; návrh verze (Calendar 0.5.0 jako MINOR, stejně jako dřívější rozšíření schémat Prismu a XML; ostatní podle skutečných změn); sestavení do `artifacts/current` po schválení. | Kandidát k vydání a review. |

## 10. Náročnost bloků (1–10)

| Blok | Náročnost | Zdůvodnění |
| --- | ---: | --- |
| CAL-S1 | 6 | Datová vrstva je čistá a striktní, existují `WriteMigration` i upgrade payloadu. Práci přidává schéma podle obsahu, zpětná kompatibilita záloh, tři opravy Merge a preference v záloze. |
| CAL-S2 | 7 | Nejrizikovější část: geometrie, překryvy, adaptivní režimy, nový panel, přístupnost a výkon. |
| CAL-S3 | 6 | Jeden editor ve dvou hostitelích s ochranou textu, přepočty času a integrace všech stávajících postupů. |
| CAL-S4 | 5 | Rozsáhlá, ale známá kvalifikace; navíc test se starším sestavením. |
| **Celkem** | **6** | Předběžný odhad 6/10 se potvrzuje (horní hranice). Bez detailu (O4) a bez zálohy preferencí (O6) by S1 klesl na 5; se zobrazením času na domovské kartě (O10) se celek nemění. |

Upřesnění oblastí ROADMAP: časový datový model 5 (nižší díky čisté architektuře), migrace 5 (bez transformace existujících dat), integrace záloh 5, interaktivní osa 7, překryvy 6 (oddělený testovatelný engine), rozdělení plochy 4 (adaptivní režim), editor 5, navigace a hledání 4, testování 6.

## 11. Otevřená rozhodnutí

Rozhodnutí k review a schválení před CAL-S1. U každého je doporučení.

| ID | Otázka | Doporučení |
| --- | --- | --- |
| O1 | Reprezentace času | Začátek + délka v minutách, konec odvozený (4.1, varianta B). |
| O2 | Verze `calendar.json` | Schéma podle obsahu: 1 bez časovaných záznamů (bajtově shodné), 2 s nimi. Alternativa: trvalé schéma 2 po prvním přechodu. |
| O3 | Ochranná kopie | Jen při prvním přechodu 1 → 2 (`migration\`); bez automatického mazání. |
| O4 | Volitelný detail (ROADMAP „detail/poznámka“) | Zahrnout do schématu 2 pro všechny záznamy (víceřádkový, nejvýše 2 000 znaků, v hledání a tooltipu, ne v kopii týdne), aby nebyla potřeba druhá změna schématu. Alternativa: odložit. |
| O5 | Výchozí délka při zadání jen začátku | 60 min; rychlé volby 15/30/60/90 min. |
| O6 | Preference rozložení | `workspace.json` mimo `calendar.json`, součást payloadu 2 a druhý cíl obnovy. Alternativa: preference mimo zálohu (nižší náročnost). |
| O7 | Komponenta děliče | Aditivní `RatioSplitContainer` v `RadimHub.Controls` (MINOR Controls). Alternativa: lokálně v Calendaru. |
| O8 | Levý panel v rozděleném režimu | Kompaktní souhrn: nejvýše 5 položek ve všední den, „+N dalších“ vybere den. |
| O9 | Umístění editoru | Rychlý zápis bez času inline vlevo, časované události v pravém panelu, „Přidat čas“ přesune koncept. |
| O10 | Čas na domovské kartě | Zobrazit „09:00“ u dnešních událostí v CAL-S3 (malá změna Shellu, posouzení verze Shellu). Alternativa: jen chronologické pořadí bez změny Shellu. |
| O11 | Úzké okno | Přepínač Týden/Den v záhlaví, sidebar zůstává. |
| O12 | Souhlas s commity a pushem pro CAL-S1 až CAL-S4 | Udělit pro pracovní větev `feature/calendar-split-workspace` po blocích, ne pro `main`. |
