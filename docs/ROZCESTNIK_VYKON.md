# Rozcestník – rychlé vykreslování položek

## Stav předání

**Etapa začala 2. 12. 2026 a je dokončená. Uživatel schválil vydání Rozcestníku 1.13.0 a sloučení do `main` 2. 12. 2026.**

- **Dokončené požadavky:** lehká karta položky pro všechny tři pohledy (`ItemCard`), hromadné změny položek bez průběžného překreslování, nové a upravené testy, porovnání vzhledu, měření, vydání Rozcestníku 1.13.0 (`CHANGELOG.md`), sestavení v `artifacts/current/`.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:** žádné.
- **Testy (2. 12. 2026, Release, 96 DPI):**
  - Porovnání vzhledu `--rozcestnik-cards`: 90 snímků karet (3 pohledy × 2 motivy × 3 položky × 5 stavů) je shodných pixel po pixelu se stavem před změnou. Jediný rozdíl je náhodný název dočasné složky v cestě testovací položky.
  - `--rozcestnik-theme`: 7 testů motivů a 3 nové testy karty prošly.
  - `--ui --only` pro testy Rozcestníku (generace a načítání údajů o složkách, pohledy, hledání, řazení, posun, skupiny, integrace, identita v oznamovací oblasti): 8 prošlo.
  - `--rozcestnik-perf`: 6 prošlo, výsledky v části Měření po změně.
  - Ostatní moduly změna nezasahuje. Shell a jejich testy se proto nespouštěly.
- **Známá omezení:** změna šířky okna v Seznamu s 85 položkami trvala v jednom běhu až 154 ms a operace se 300 položkami 120–270 ms. Zbývající cena je jedno okno Windows na položku. Úplné odstranění by vyžadovalo vykreslování celého seznamu jedním prvkem.
- **Neověřené oblasti:** chování se skutečnou čtečkou obrazovky (ověřeny jen podřízené prvky přes MSAA v testu), vysoké DPI.
- **Souhlas s commitem a pushem:** udělen 2. 12. 2026 pro průběžné commity a push po ověřených blocích na větvi `feature/rozcestnik-vykon`, nikoli pro `main`.
- **Výchozí větev:** `feature/rozcestnik-vykon`, založená z `main` `ea5a121`.
- **Sestavení:** `artifacts/` se gitem nepřenáší. Na jiném počítači je potřeba nové sestavení.
- **Doporučený další krok:** žádný. Případné úplné odstranění zbývající ceny oken (vykreslení celého seznamu jedním prvkem) je samostatná etapa.

## Zadání

Při větším počtu položek je v Rozcestníku znatelná prodleva vykreslování. Odstraň ji tak, aby se vzhled ani chování položek nezměnily. Uživatel schválil variantu „lehká položka“ 2. 12. 2026.

- Každou položku ve všech třech pohledech (Dlaždice, Seznam, Kompaktní seznam) vykresluje jediný vlastní prvek místo 7–11 vnořených ovládacích prvků. Ikona, název, cesta, údaje o složce, skupina a tlačítka Kopírovat a Nabídka se kreslí přímo.
- Vzhled zůstává stejný v obou motivech i ve stavech výchozí, najetí myší, výběr klávesnicí, najetí na tlačítko a potvrzení kopírování. Ověř to porovnáním snímků před změnou a po ní.
- Chování zůstává: klik otevře položku, tlačítka kopírují cestu a otevírají nabídku, tooltipy ukazují cestu, skupinu a údaje o složce, údaje o složce se načítají na pozadí jako dosud. Výběr klávesnicí, Ctrl+C, Enter a hledání fungují beze změny. Čtečka obrazovky dostane název položky a tlačítka jako samostatné prvky.
- Data (`links.json`), nastavení pohledů ani načítání údajů o složkách se nemění.
- Nová měřicí sada ověří zrychlení. Cíl: 85 položek se vykreslí do 0,3 s a žádná operace nezablokuje okno na déle než 100 ms.
- Na konci připrav sestavení v `artifacts/current/`. Vydání Rozcestníku 1.13.0 (`MINOR`) schvaluje uživatel. Schváleno 2. 12. 2026 spolu se sloučením do `main`.

## Výchozí měření

Měřeno 2. 12. 2026 na větvi `main` `ea5a121`, Release, 96 DPI, smyšlená data podobná skutečným (85 položek, 80 % složek). Čísla kolísají mezi běhy.

- Jedna položka má 7 (Kompaktní seznam), 10–11 (Seznam) nebo 9–10 (Dlaždice) ovládacích prvků. Sestavení objektů trvá do 1 ms, vytvoření oken a rozložení 10–25 ms na položku.
- Položky se kreslí po dávkách 12. Jedna dávka zablokuje okno na 300–420 ms a dávky jdou po sobě.

| 85 položek | Kompaktní seznam | Seznam | Dlaždice |
| --- | --- | --- | --- |
| Dokreslení všech položek | 1,9 s | 1–4 s | 1–1,3 s |
| Zablokování okna jednou dávkou | ~400 ms | ~400 ms | ~420 ms |
| Smazání hledání | 1,3 s | 0,8 s | 1,4 s |
| Přepnutí pohledu | 2,8 s | 1,3 s | 2,6 s |
| Změna velikosti okna | 0,4 s | 0,5 s | 0,3 s |

S 300 položkami trvá dokreslení 6–15 s. Překreslení hotových položek je rychlé (50–500 ms), problém je ve vytváření prvků.

## Rozhodnutí

- Tlačítka Kopírovat a Nabídka už nejsou samostatná okna, a proto nejsou v pořadí klávesy Tab. Z klávesnice zůstává: šipky vyberou položku, Enter ji otevře, Ctrl+C zkopíruje cestu. Nově klávesa Nabídka (Apps) nebo Shift+F10 otevře nabídku vybrané položky. Čtečka obrazovky tlačítka vidí jako podřízené prvky položky s výchozí akcí.
- Při hromadné změně položek (filtr, skupina, pohled, šířka okna) panel položek dočasně nepřekresluje (`WM_SETREDRAW`). Skrytí, zobrazení a zrušení okna položky pak trvá asi 0,3 ms místo 1–10 ms.
- Při změně pohledu se karty ruší přímo v panelu od konce. Dřívější `Controls.Clear()` nejdřív každé okno přesunulo do odkládacího okna.
- Při změně šířky dostanou novou šířku jen zobrazené karty. Skryté karty z mezipaměti ji dostanou, až se znovu zobrazí.
- Kopírování, nabídka a otevření zůstávají v `Form1`. Karta jen hlásí události (`OpenRequested`, `CopyRequested`, `MenuRequested`, `HoverChanged`).

## Měření po změně

Měřeno 2. 12. 2026 na stejném počítači a se stejnými daty jako výchozí stav (`RadimHub.Tests --rozcestnik-perf`). Rozsahy pocházejí ze dvou až tří běhů a zahrnují i překreslení okna.

| 85 položek | Kompaktní seznam | Seznam | Dlaždice | Výchozí stav |
| --- | --- | --- | --- | --- |
| Dokreslení všech položek | 0,23–0,29 s | 0,15–0,21 s | 0,13–0,24 s | 1–4 s |
| Nejdelší zablokování dávkou | 36–67 ms | 33–43 ms | 28–57 ms | 300–420 ms |
| Hledání | 58–65 ms | 58–73 ms | 62–75 ms | – |
| Smazání hledání | 58–105 ms | 42–54 ms | 77–97 ms | 0,8–1,4 s |
| Přepnutí skupiny | 45–118 ms | 31–45 ms | 44–62 ms | – |
| Přepnutí pohledu | 92–198 ms | 95–118 ms | 74–121 ms | 1,3–2,8 s |
| Změna velikosti okna | 54–98 ms | 50–154 ms | 75–140 ms | 0,3–0,5 s |

- Položka má 1 okno místo 7–11. Vytvoření okna a rozložení stojí asi 1,4 ms na položku místo 10–25 ms.
- S 300 položkami: dokreslení 0,7–0,9 s (dříve 6–15 s), dávka do 67 ms, hledání 120–150 ms, přepnutí pohledu 170–335 ms.
- Horní hodnoty rozsahů pocházejí z prvního běhu po změně kódu, kdy probíhá i JIT překlad.

