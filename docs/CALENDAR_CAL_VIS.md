# RadimNexus – CAL-VIS: Calendar Advanced Event Visualization

## 1. Výchozí stav a rozsah (CAL-VIS-00)

- **Datum zahájení:** 18. 12. 2026
- **Výchozí commit `main`:** `2fb54d288ab821396e36e62a6d093f3c28efb343` (vydaný Mastermind 0.3.0, čistý pracovní strom).
- **Pracovní větev:** `feature/calendar-advanced-visualization` (založena z `main`).
- **Cílová verze:** `RadimHub.Kalendar` `0.7.0` → **`0.8.0`** (MINOR; zvýšení pouze v pracovní větvi dle pravidel verzování; `RadimHub.Shell` `0.13.0` a všechny ostatní moduly beze změny).
- **Ochrana souběžného vývoje:** žádné zásahy do Mastermindu, jeho větví, Shell verze, `artifacts/current` ani ostrého profilu.
- **Rozsah:** CAL-VIS-00 až CAL-VIS-06 (měsíční přehled, týdenní přehled se svislými pruhy, kompaktní celodenní/vícedenní oblast, časové překryvy, vizuální sjednocení a přístupnost, kvalifikace a izolovaný kandidát v `artifacts/cal-vis/candidate`).
- **Mimo rozsah:** opakování událostí, manipulace tažením, synchronizace Outlooku, plošný redesign, změny datového formátu a Backup V2.

---

## 2. Zjištěná stávající pravidla časových hranic, modelu a kategorií

Ověřeno přímo ve zdrojovém kódu `src/Modules/Kalendar/Data/` a `UI/`:

1. **Datový model (`CalendarNote`, `CalendarDocument` schéma 1–3):**
   - Každý záznam má stabilní unikátní `Guid Id`, monotónní `long Sequence`, jednořádkový `Text` (≤ 500 znaků), `DateOnly From`, `DateOnly To`, `NoteKind Kind`, volitelný `TimeSlot? Time`, volitelný víceřádkový `string? Detail` (≤ 2 000 znaků) a `bool AllDay`.
   - Rozlišují se tři režimy záznamu:
     - **Časovaná událost:** `Time != null && !AllDay`
     - **Celodenní událost:** `AllDay && Time == null`
     - **Poznámka bez času:** `!AllDay && Time == null` (zůstává samostatným typem v „Poznámky dne“, nepřevádí se na celodenní událost)
   - **Závěr k datovému kontraktu:** Stávající datový kontrakt (`calendar.json` schéma 1–3), `CalendarStore`, `CalendarBook`, `NoteEditor` i `CalendarTransfer` (Backup V2) plně podporují všechny požadavky CAL-VIS. **Žádná změna datového kontraktu ani schématu není potřeba.**

2. **Pravidla časových hranic (`CalendarNote.cs`, `TimeText.cs`, `TimelineLayout.cs`):**
   - **Kalendářní dny (`From`, `To`):** Obě hranice jsou **inkluzivní** `DateOnly`. Počet dní je `DayCount = To.DayNumber - From.DayNumber + 1`, interní exkluzivní koncový den je `ExclusiveDay = To.DayNumber + 1`. `Covers(day)` platí pro `From <= day && day.DayNumber < ExclusiveDay`.
   - **Celodenní událost:** `From..To` inkluzivní (jednodenní má `From == To`, vícedenní `To > From`), exkluzivní konec je `To.AddDays(1)` (`ExclusiveDay`).
   - **Časovaný interval (`TimeSlot(StartMinute, DurationMinutes)`):** Lokální nominální občanský čas (žádná implicitní konverze do UTC). `StartMinute ∈ [0, 1439]` je **inkluzivní**, `EndMinute = StartMinute + DurationMinutes` je **exkluzivní** (`DurationMinutes >= 1`).
   - **Navazující intervaly:** `a.EndMinute == b.StartMinute` **není překryv** (`TimelineLayout` kontroluje `a.StartMinute < b.EndMinute && b.StartMinute < a.EndMinute`).
   - **Událost končící přesně v `00:00` (`24:00`):** Podle `NoteRules.TimeProblem` platí `(EndMinute - 1) / 1440 == To.DayNumber - From.DayNumber`. Např. `22:00–24:00` (`StartMinute = 1320, DurationMinutes = 120, EndMinute = 1440`) má `(1440 - 1) / 1440 == 0` → `To == From`, takže se **nezobrazuje v následujícím dni**.
   - **Přesah přes půlnoc:** `CalendarNote.Slice(day)` vrací pro každý dotčený den výřez v nominálních minutách `[max(0, StartMinute - offset), min(1440, EndMinute - offset))`.
   - **Letní a zimní čas (23 h a 25 h):** Osa zůstává nominální 00:00–24:00, `DateOnly.DayNumber` zajišťuje přesný výpočet pořadí dne a rozsahu přes přechod DST, `TimeText.ClockChangeOn(zone, day)` detekuje dny změny času a `TimeText.Warning(from, slot, zone)` upozorňuje na neexistující/dvojznačný čas.
   - **Týden:** ISO 8601 (`IsoWeek`), týden vždy začíná **pondělím** (`Monday..Sunday`).

3. **Kategorie a barvy (`NoteKind`, `KalendarPalette`):**
   - Existují 4 druhy: `Volno` (zelená, kolečko), `HomeOffice` (modrá, čtverec), `Lekar` (žlutá/jantarová, trojúhelník), `Jine` (neutrální šedobřidlicová, kosočtverec).
   - `NoteKind.Jine` slouží jako neutrální výchozí kategorie/barva motivu; nevzniká žádná nová infrastruktura kategorií.

4. **Minimální čitelná velikost karty na časové ose (`TimelineCanvas`):**
   - Převzato ze stávajícího kódu (`TimelineCanvas.cs`): minimální šířka sloupce **`ColumnLogical = 90` logických px** (≥ 60 efektivních px) a minimální výška bloku **`MinimumBlockLogical = 22` logických px** (≥ 20 efektivních px). Pod tímto limitem se automaticky aktivuje vyhrazený sloupec přetečení `+N`.

---

## 3. Technický návrh CAL-VIS-01 až CAL-VIS-06

1. **Společná čistá výpočetní vrstva (`Data/EventSpanLayout.cs`):**
   - **Klasifikace událostí:**
     - **Vícedenní pruh (`IsBarEvent`):** `(AllDay && DayCount > 1) || (IsTimed && Time.Value.DurationMinutes >= 1440 && IsMultiDay)`. *(Pozn.: jednodenní časovaná událost `00:00–24:00` s `DayCount == 1` zůstává na hodinové ose kvůli plné zpětné kompatibilitě s CAL-R10; jakákoli vícedenní časovaná událost ≥ 24 h je pruh i součást celodenní/vícedenní oblasti.)*
     - **Krátká časovaná událost přes půlnoc (`IsTimedOvernight`):** `IsTimed && Time.Value.DurationMinutes < 1440 && IsMultiDay` — **není pruh**; zobrazí se v každém dotčeném dni jako běžná časovaná položka s nebarevnou indikací pokračování (`→` na konci odchozího dne, `↳` na začátku navazujícího dne).
     - **Celodenní/vícedenní oblast (`IsAllDayStripEvent`):** `AllDay || IsBarEvent(note)`. Pro `DayCount > 1` formátuje pořadí dne a délku `"{Text} · {k}. den z {N}"` (stejně pro celodenní i vícedenní časované události).
   - **Deterministické řazení pro dráhy (`CompareForLanes`):**
     1. Začátek vzestupně (`From`, u stejného dne `AllDay` / `Time?.StartMinute ?? -1`),
     2. Delší trvání dříve (`DayCount` sestupně, pak `DurationMinutes` sestupně),
     3. Stabilní identita události (`Id` vzestupně).
   - **Týdenní segmentace (`LayoutWeekBars`):** pro rozsah `[Monday, Sunday]` (případně měsíc 6 týdnů po 7 dnech) vytvoří segmenty s pevnou dráhou v rámci týdne, přesným příznakem skutečného začátku/konce vs. pokračování přes hranici týdne/měsíce (`ContinuesBefore`, `ContinuesAfter`), a deterministickým přetečením nad `maxLanes`.
   - **Sdílený formát tooltipu (`EventTooltip.Build`):** úplný název, začátek, konec, délka, případné pořadí dne, kategorie (s tvarem značky), varování DST a zkrácená poznámka (`Detail` ≤ 240 znaků + `…`). Dostupný při najetí myší i při fokusu klávesnicí.

2. **CAL-VIS-01 – Měsíční přehled (`UI/MonthCalendarView.cs` + přepínač v `KalendarWorkspace`):**
   - V záhlaví pracovní plochy přepínač pohledu `Týden | Měsíc` (výchozí zůstává rozdělená pracovní plocha `Týden | Den`, aby zůstaly zachovány všechny existující cesty i testy).
   - Měsíční mřížka 6 × 7 (Po–Ne) s vodorovnými souvislými pruhy vícedenních událostí (název 1× za týdenní segment, zaoblení pouze skutečných konců, nebarevné šipky pokračování `‹` / `›`), běžnými jednodenními položkami (včetně přesahu půlnoci `< 24 h` s `→`/`↳`), per-day přetečením `+N další` (otevírá přístupnou nabídku všech skrytých událostí dne, `Esc` zavírá).
   - Kliknutí na libovolný segment zvýrazní všechny segmenty téže události a otevře stávající `NoteEditor` v pravém panelu (při úpravě se dočasně zobrazí panel editoru vedle měsíce, v úzkém okně se přepne na editor); kliknutí do volného místa dne vybere den.
   - Navigace mezi měsíci (`<`, `Dnes`, `>`, `PageUp`/`PageDown`, `Alt+Left`/`Alt+Right`) a klávesové procházení s **jednou zastávkou na událost** (nikoli na každý segment).

3. **CAL-VIS-02 – Týdenní přehled (svislé pruhy v `DaysPanel` / `DayRow`):**
   - V levém panelu týdne vyhrazený svislý pás pruhů vícedenních událostí mezi záhlavím dne a běžnými položkami dne; každý svislý pruh přesně navazuje na skutečné svislé souřadnice `Top`–`Bottom` dotčených `DayRow` i při proměnné výšce řádků.
   - Maximální počet svislých drah podle šířky panelu týdne (`DaysPanel`):
     - `< 360` logických px → **2 dráhy**
     - `360–519` logických px → **3 dráhy**
     - `≥ 520` logických px → **4 dráhy**
     - Nad tento limit vyhrazena poslední dráha / indikátor přetečení `+N`, který otevře přístupnou nabídku všech skrytých vícedenních pruhů týdne (`Esc` zavírá).
   - Vícedenní pruhové události se neopakují jako řádkové odrážky uvnitř `DayRow` (tím se eliminuje duplicitní vizuální šum); běžné jednodenní položky, poznámky a `< 24 h` přesahy půlnoci zůstávají v řádcích dnů bez zakrývání.
   - Kliknutí na libovolný svislý segment otevře editor původní události; kliknutí na volnou část dne nadále vybírá den; klávesová navigace má jednu zastávku na pruhovou událost.

4. **CAL-VIS-03 – Celodenní oblast (`DayPanel.cs` → `AllDayList`):**
   - Samostatná kompaktní oblast nad časovou osou vybraného dne pro celodenní události (`AllDay`) i vícedenní časované události (`≥ 24 h`, bez překlasifikování jejich datového typu).
   - U vícedenních událostí zobrazí pořadí dne a celkovou délku (`Dovolená · 3. den z 5`).
   - Při prázdné oblasti nezabírá zbytečné místo (kompaktní pruh bez prázdného bloku); při přetečení zachovává plynulou dostupnost všech položek. Oddíl „Poznámky dne“ pro záznamy bez času zůstává oddělený.
   - Krátké časované události přes půlnoc (`< 24 h`) zůstávají na hodinové ose s nebarevnou indikací pokračování.

5. **CAL-VIS-04 – Překryvy na časové ose (`TimelineLayout.cs`, `TimelineCanvas`):**
   - Rozložení vedle sebe deterministicky, navazující intervaly bez překryvu nespotřebují další sloupec, Outlook-style roztažení doprava do volných sloupců (`ColumnSpan`), minimální čitelná velikost karty (`90 × 22` logických px) a přetečení `+N` při jejím podkročení.
   - Sdílená geometrie kreslení a hit-testu; samostatné události stejného názvu se nikdy neslučují.
   - Přesah půlnoci (`< 24 h`) má viditelnou nebarevnou indikaci pokračování (`→` / `↳`) a rovné hrany na hranici půlnoci.

6. **CAL-VIS-05 – Vizuální sjednocení a přístupnost (`KalendarPalette.cs` + všechny pohledy):**
   - Jemné podbarvení (`Tint`) a výraznější okraj (`Border`) podle existující kategorie (`NoteKind`), neutrální výchozí motiv pro `Jine`, vysoký kontrast textu i stavu výběru v Dark i Light motivu.
   - Sjednocený bohatý tooltip (úplný název, začátek, konec, délka, poznámka) dostupný myší i při fokusu klávesnicí.
   - Nebarevné indikace pokračování (`‹`/`›`, `▲`/`▼`, `→`/`↳`, rovné hrany na pokračujícím konci).
   - Přístupnost: `AccessibleName` pro pruhy a přetečení, `Esc` zavírá nabídky přetečení, 1 zastávka klávesnice na událost.

---

## 4. Průběžný stav bloků

| Blok | Stav | Poznámka |
| --- | --- | --- |
| CAL-VIS-00 | **Hotovo** | Audit dokončen, větev `feature/calendar-advanced-visualization` založena z `2fb54d2`, baseline datové testy `79 / 79 PASS` (25,68 s), pravidla a návrh zapsány výše. |
| CAL-VIS-01 | **Hotovo** | Implementována společná vrstva `Data/EventSpanLayout.cs`, pomocníky `KalendarPalette` (`EventFill`, `EventBorder`, `SelectiveRounded`) a měsíční přehled `UI/MonthCalendarView.cs` s přepínačem `Týden | Měsíc` v `KalendarWorkspace.cs`. Debug build 0 varování, `CAL-VIS` + `Timeline` testy `15 / 15 PASS` (7,19 s). |
| CAL-VIS-02 | **Hotovo** | Implementován `UI/WeekBarStrip.cs` v `DaysPanel` (svislé pruhy napojené na proměnlivé výšky `DayRow`, zaoblení jen skutečných konců, `▲`/`▼` indikace pokračování, limit drah 2/3/4 podle šířky + přístupné přetečení `+N`, klik na segment otevře editor, klik na volný den vybírá den). Debug build 0 varování, cílené UI testy `3 / 3 PASS` (23 s). |
| CAL-VIS-03 | **Hotovo** | `DayPanel.cs` + `DayRow.cs`: `AllDayList` zobrazuje celodenní i vícedenní časované události (`≥ 24 h`, bez překlasifikování) s pořadím dne (`Dovolená · 3. den z 5`), prázdná oblast se sbalí bez prázdného řádku, `< 24 h` přesah zůstává na hodinové ose. |
| CAL-VIS-04 | **Hotovo** | `TimelineLayout.cs` + `TimelineCanvas` (`DayPanel.cs`): deterministické rozložení vedle sebe, Outlook-style roztažení doprava (`ColumnSpan`), navazující intervaly bez zbytečného sloupce, minimum `90 × 22` logických px + `+N` přetečení, sdílená geometrie kreslení/hit-testu, přesah půlnoci (`< 24 h`) s rovnými hranami a `↳`/`→`. |
| CAL-VIS-05 | **Hotovo** | Sjednocené kategorie `EventFill`/`EventBorder` (kontrast textu ≥ 4,5:1 v Dark i Light), neutrální motiv pro `Jine`, sjednocený `EventSpanLayout.BuildTooltip` myší i při klávesovém fokusu, nebarevné indikace pokračování (`‹`/`›`, `▲`/`▼`, `→`/`↳`), 1 klávesová zastávka na událost, `Esc` zavírá přetečení, přepínač `Týden | Měsíc` v sidebaru pro bezchybné malé okno (`840 × 600` i `784 × 521`). Debug `CAL-VIS` UI + snímky `6 / 6 PASS`, `--data` `85 / 85 PASS`, cílené `CopyWeekHeaderFits` + `CompactWeek` `2 / 2 PASS`. |
| CAL-VIS-06 | Probíhá | Kvalifikace: vizuální matice zkontrolována, zbývá Backup V2 smoke test, navýšení verze na `0.8.0`, Release build + měření výkonu a izolovaný Windows x64 kandidát. |
