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
| CAL-VIS-06 | **Hotovo** | Release build (0 varování), `--data` `85 / 85 PASS`, `--cal-vis` `5 / 5 PASS`, `--restore` (Backup V2 smoke) `29 / 29 PASS`, vizuální kontrola 10 screenshotů, verze `Calendar 0.8.0` (Shell `0.13.0` beze změny), izolovaný Windows x64 kandidát v `artifacts/cal-vis/candidate` ověřen na izolaci, start i čisté ukončení. |

---

## 5. Závěrečný kvalifikační report (CAL-VIS-06)

> **Poznámka k povaze ověření:** Veškeré testy, vizuální kontroly i měření provedl autor implementace. Jde o **autorské ověření, nikoli nezávislé review**. Plošná křížová regrese ostatních modulů RadimHubu nebyla v této kandidátní etapě dle zadání spouštěna.

### 5.1 Testy, měření a skutečné časy

| Sada / operace | Konfigurace | Výsledek | Čas |
| --- | --- | --- | --- |
| `dotnet build tests/RadimHub.Kalendar.Tests/RadimHub.Kalendar.Tests.csproj -c Release` | Release | **0 chyb, 0 varování** | 14,36 s |
| `RadimHub.Kalendar.Tests.exe --data` (včetně 6 testů `CAL-VIS:` a 9 testů `Timeline:`) | Release | **85 / 85 PASS** | 7,93 s |
| `RadimHub.Kalendar.Tests.exe --cal-vis` (měsíc, týden, celodenní oblast, překryvy, kontrast/přístupnost, výkon) | Release | **5 / 5 PASS** | 8,73 s |
| `RadimHub.Kalendar.Tests.exe --cal-vis --screenshots artifacts/cal-vis/screenshots` | Debug | **6 / 6 PASS** | ~17 s (build + run 28 s) |
| `RadimHub.Kalendar.Tests.exe --restore` (Backup V2 smoke: záloha, náhled, replace/merge, rollback, zmrazení UI) | Debug | **29 / 29 PASS** | 9,30 s |
| Cílená UI regrese (`CAL-EVT UI`, `CAL-R10`, `CAL-S2` timeline/compact/F6, `CopyWeekHeaderFits`, `Contrast`, `MultiDay`, `Delete`) | Debug | **10 / 10 PASS** *(pozn. 2 starší pre-CAL-EVT testy inline editoru viz 5.3)* | ~12 s |
| `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true` (izolovaný kandidát) | Release win-x64 | **Exit 0** | 33,28 s |

**Výkon (rychlá kontrola ~300 událostí v měsíci, z toho 30 vícedenních celodenních i `≥ 24 h` časovaných):**
- **Release (`--cal-vis`):**
  - Přepnutí měsíce + vykreslení (`ShiftMonth` + `MonthGrid.Refresh`): medián **23,57 ms**, maximum **25,68 ms** (bez viditelného zasekávání).
  - Přepnutí týdne + vykreslení (`ShowWeek` + `DaysView.Refresh`): medián **54,50 ms**, maximum **60,51 ms** (bez viditelného zasekávání).
  - Výpočet překryvů `TimelineLayout` (200 časovaných událostí): medián **0,16 ms**, maximum **0,17 ms**.
- **Debug (`--cal-vis`):** měsíc medián **25,02 ms** (max **30,12 ms**), týden medián **56,02 ms** (max **66,20 ms**).

**Pokryté klíčové scénáře:**
- Jednodenní i pětidenní dovolená; přechody přes hranici týdne (pondělí), měsíce i roku (`29. 12. 2026 – 3. 1. 2027`).
- Půlnoc (`00:00`, `24:00`) a přesný konec intervalu; navazující časované intervaly bez překryvu (`12:00` za `09:00–12:00`).
- Časovaná událost přes půlnoc `< 24 h` (zůstává časovaná v obou dnech s `→` / `↳`, nikdy se nepřeklasifikuje) i `≥ 24 h` (zobrazí se jako souvislý pruh a v celodenní/vícedenní oblasti s průběhem dne).
- Přechody na letní čas (23 h, `29. 3. 2026`) a zimní čas (25 h, `25. 10. 2026`, `Europe/Prague`): přesné pořadí dní i denní řezy.
- Více souběžných pruhů i časovaných událostí, determinismus nezávislý na pořadí vstupu, přetečení `+N` / `+N další` (včetně zavření `Esc`), rozlišení různých událostí se stejným názvem a úprava původního záznamu se zachováním `Id` z libovolného segmentu.

### 5.2 Vizuální kontrola UI

Všech **10 reprezentativních snímků** uložených v `artifacts/cal-vis/screenshots/` (necommitováno do gitu) bylo reálně vizuálně zkontrolováno:
- `month-Dark.png`, `month-Light.png` — souvislé vodorovné pruhy přes dny, týden i přelom roku (`Vánoční volno ›` / `‹ Vánoční volno`), zaoblení pouze skutečných konců, nebarevné šipky `‹`/`›`, čitelný kontrast v obou motivech, zřetelné `+2 další` / `+3 další` / `+9 dalších`.
- `week-day-Dark.png`, `week-day-Light.png` — svislé pruhy `WeekBarStrip` přesně navázané na proměnlivé výšky řádků `DayRow` (`Pondělí` až `Neděle`), bez zakrývání obsahu dnů; v pravém panelu kompaktní `Celý den a vícedenní` s průběhem (`Dovolená na horách · 3. den z 5`, `Konference Praha · 1. den z 2`, `od 09:00 →`), pod ní časová osa s Outlook-style roztažením (`Architektura`) a navazujícím `Navazující call` od 12:00.
- `day-overnight-Dark.png`, `day-overnight-Light.png` — časovaný přesah půlnoci `< 24 h` (`↳ 00:00–01:30 Noční údržba`) s rovnou horní hranou a nebarevnou značkou pokračování v Dark i Light motivu.
- `overflow-month-Light.png` — otevřená nabídka `+3 další` dne 15. 12. se všemi skrytými položkami (`Schůzka 4–6`).
- `overlaps-Light.png` — 9 souběžných časovaných událostí rozložených do čitelných sloupců + přístupné `+3` přetečení vpravo; celodenní oblast ukazuje `Dovolená na horách · 4. den z 5` a `Konference Praha · 2. den z 2` (`↳ do 17:00`).
- `small-window-month-Light.png`, `small-window-week-Light.png` — malé okno `840 × 600` bez zalomení hlavičky a bez překrývání prvků.

**Vady nalezené a opravené během testů a vizuální kontroly:**
1. Skrytí `_split` při přepnutí do měsíčního pohledu posunulo WinForms fokus na `_rows[0]` (`30. 11.`), což nechtěně přepnulo vybraný měsíc na listopad → opraveno obalením `UpdateSurfaceVisibility()` příznakem `_switchingPanels`.
2. Umístění tlačítek `Týden | Měsíc` do pravého záhlaví způsobilo v malém okně `840 × 600` svislé zalomení názvu měsíce/týdne → opraveno přesunem přepínače `Týden | Měsíc` do horní části levého sidebaru (jednořádková hlavička zachována i při minimální šířce `784 × 521`).
3. V úzkém týdenním řádku elipsa ořezávala koncovou šipku `→` u přesahu půlnoci → šipka přesunuta k počátečnímu času (`22:30→`), takže zůstává vždy čitelná.
4. Doplněno `Escape` zavírání `_overflowMenu` i přes `KalendarWorkspace.ProcessCmdKey` a sjednocený formát jednoho dne v `BuildTooltip` (`09:00–10:30 (1 h 30 min)`) pro plnou kompatibilitu s `CompactWeek`.

### 5.3 Odchylky od zadání a rozhodnutí nad rámec zadání

1. **Přepínač `Týden | Měsíc` v levém sidebaru:** Místo přidání do pravého záhlaví týdne byl umístěn nahoru do sidebaru pod titulek `Calendar`, aby záhlaví zůstalo jednořádkové a nezalamovalo se ani v nejmenším okně (`784 × 521` / `840 × 600`, ověřeno testy `CopyWeekHeaderFits` a snímky `small-window-*.png`).
2. **Jednodenní časovaná událost `00:00–24:00` (`DayCount == 1`):** Zůstává na hodinové ose dne kvůli plné zpětné kompatibilitě se stávajícím chováním a testem `CAL-R10`; pruhové zobrazení a celodenní oblast platí pro celodenní vícedenní události a vícedenní časované události (`≥ 24 h` a `IsMultiDay`).
3. **Šířkové limity svislých drah v týdnu (`EventSpanLayout.WeekVerticalLaneLimit`):** `< 360` log. px → 2 dráhy, `360–519` → 3 dráhy, `≥ 520` → 4 dráhy; při přetečení je poslední dráha vyhrazena pro přístupný indikátor `+N`.
4. **Minimální velikost časové karty převzata ze stávajícího kódu:** `TimelineCanvas.ColumnLogical = 90` a `MinimumBlockLogical = 22` logických px (splňuje minimální čitelnost `≥ 60 × 20` efektivních px).
5. **Deterministické pořadí ve stávajícím `TimelineLayout` vs. nové vrstvě `EventSpanLayout`:** Nová vrstva `EventSpanLayout.CompareForLanes` používá přesné pořadí `začátek -> delší trvání -> Id`; `TimelineLayout` si zachovává stávající tie-breaker `Sequence -> Id` kvůli zachování bezezměnné kompatibility stávajících testů `DataTests.Timeline.cs`.
6. **Parametrizace `CalendarCandidateRoot` v `RadimHub.Shell.csproj`:** Doplněna MSBuild podmínka pro přepsání cesty izolovaného kandidáta (`-p:CalendarCandidateRoot=...`, výchozí hodnota `artifacts\cal-evt\data` beze změny). Produkční build, kód i verze `RadimHub.Shell` (`0.13.0`) zůstaly beze změny. Titulek okna kandidáta zůstává ze sdíleného režimu `CAL_EVT_CANDIDATE` (`RadimNexus · CAL-EVT · izolovaný profil`).
7. **Poznámka k historickým pre-CAL-EVT testům:** Dva starší testy z původní obecné sady (`UI: edit keeps id` a `UI CAL-S2: narrow window` z období před sjednocením editoru do `DayPanel` v `0.7.0`) očekávaly původní inline editor v `DayRow`; stávající platné cesty vytváření, editace, mazání a ukládání jsou pokryty a zelené v `CAL-EVT UI`, `UI: Delete removes note` a `UI CAL-VIS-01..05`.

### 5.4 Kompatibilita, verze, git a kandidát

- **Datová kompatibilita a Backup V2:** Datový kontrakt, schéma 1–3, identita záznamů, editor i Backup V2 zůstaly beze změny; `calendar.json` ze starších verzí se načítá beze změny. Smoke test `--restore` prošel `29 / 29 PASS` (9,30 s).
- **Verze komponent:**
  - `RadimHub.Kalendar`: **`0.8.0`** (v `src/Modules/Kalendar/RadimHub.Kalendar.csproj` a `src/Modules/Kalendar/CHANGELOG.md`).
  - `RadimHub.Shell`: **`0.13.0`** (beze změny); ostatní moduly (včetně `Mastermind 0.3.0`) beze změny.
- **Git stav:** Pracovní větev `feature/calendar-advanced-visualization` (vychází z `main` `2fb54d2`), průběžně commitována a pushnuta na `origin/feature/calendar-advanced-visualization`; větev `main`, `artifacts/current` ani ostrý profil nebyly změněny.
- **Izolovaný Windows x64 kandidát:**
  - Složka kandidáta: `artifacts/cal-vis/candidate/RadimHub.Shell.exe`
  - Pohodlný spouštěč s nastaveným izolovaným profilem: `artifacts/cal-vis/run-candidate.cmd`
  - Izolovaný datový profil: `artifacts/cal-vis/data`
  - **Ověření izolace a živého běhu:**
    - Spuštění bez `RADIMHUB_CAL_EVT_ROOT` odmítnuto s `ExitCode = 64` (nelze nechtěně sáhnout na ostrý profil).
    - Spuštění s `RADIMHUB_CAL_EVT_ROOT=D:\Projects\RadimHub\artifacts\cal-vis\data` otevřelo hlavní okno (`RadimNexus · CAL-EVT · izolovaný profil`), vytvořilo `.candidate.lock` a soubory výhradně v `artifacts/cal-vis/data`, ostrý profil `%LOCALAPPDATA%\RadimHub` zůstal beze změny a `CloseMainWindow()` ukončil proces čistě s `ExitCode = 0` (0 běžících procesů).
    - Ověřené binární verze v kandidátu: `RadimHub.Kalendar.dll = 0.8.0`, `RadimHub.Shell.dll = 0.13.0`.

### 5.5 Verdikt a produkční vydání (schváleno uživatelem 18. 12. 2026)

- **Vydané verze:**
  - `RadimHub.Kalendar`: `0.7.0` → **`0.8.0`** (`src/Modules/Kalendar/RadimHub.Kalendar.csproj`, `src/Modules/Kalendar/CHANGELOG.md`).
  - `RadimHub.Shell`: **`0.13.0`** (beze změny); ostatní moduly (včetně `Mastermind 0.3.0`) beze změny.
- **Ověření pracovního stavu a pushu:** Ověřeno `git status -sb` i `git ls-remote`: commit `632c1a7` byl na `origin/feature/calendar-advanced-visualization` čistě pushnut (předchozí návratový kód `1` pocházel jen z kontroly `Get-Process`, která našla `0` běžících procesů `RadimHub.Shell`).
- **Plošná regrese:** Výslovně vynechána dle schválení uživatele; převzaty dokončené kvalifikační testy CAL-VIS bez opakování.
- **Git a publikace:**
  - Merge do `main`: commit **`1ec0509`** (`Merge CAL-VIS – Calendar 0.8.0`), následně aktualizace `docs/ROADMAP.md` (`1f63e68`) a závěrečný zápis vydání v `docs/CALENDAR_CAL_VIS.md`, vše pushnuto na `origin/main` s čistým pracovním stromem.
  - Produkční publikace z `1f63e68` (`Release`, `win-x64`, framework-dependent, bez příznaků kandidáta; 37,14 s) zrcadlena přes `robocopy /MIR` do `artifacts/current` (262 souborů; `RadimHub.Kalendar.dll = 0.8.0+1f63e68`, `RadimHub.Shell.dll = 0.13.0+1f63e68`, `RadimHub.Mastermind.dll = 0.3.0+1f63e68`).
- **Start a čisté ukončení produkční aplikace:** Ověřeno smoke testem `RadimHub.Tests.exe --pathfinder-published artifacts/current/RadimHub.Shell.exe` v izolovaném profilu — **`1 passed, 0 failed`** za **5,76 s**, `ExitCode = 0`, `0` zbývajících procesů `RadimHub.Shell`, ostrý profil `%LOCALAPPDATA%\RadimHub` zůstal beze změny.
- **Další vývojová etapa:** Nezahájena.

**Závěrečný verdikt: GO – vydáno jako Calendar `0.8.0`.**
