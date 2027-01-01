# Changelog – Scribe

## 0.4.0 – 2027-01-01

Spojené vydání etap **0.3.0 (Stránky)** a **0.4.0 (Zmenšit a číst)** nad stávajícím PDFium bez nových knihoven. Profily, nastavení a zálohy z verzí 0.1.0 a 0.2.0 fungují dál; automatické zálohy se Scribe po aktualizaci stačí jednou znovu uložit v Nastavení › Zálohování › Automatické zálohy (payload zálohy 2 → 3).

- **Upravit stránky (0.3.0):** interaktivní mřížka náhledů stránek jednoho PDF s výběrem jedné i více stránek (`Ctrl+klik`, `Shift+klik`, `Ctrl+A`), přesunem přetažením i klávesami `Alt+←`/`Alt+→`, otočením vlevo/vpravo po 90°, odebráním, historií Zpět/Znovu (`Ctrl+Z`/`Ctrl+Y`), přímým uložením nového PDF, vytažením vybraných stránek a rozdělením PDF (po 1 stránce, po N stránkách nebo podle rozsahů). Původní PDF se nikdy nepřepíše.
- **Zmenšit PDF (0.4.0):** tři úrovně zmenšení (*Na e-mail* 96 DPI, *Na čtení* 150 DPI, *Na tisk* 220 DPI) s vlastními profily a zobrazením velikosti před/po a procenta úspory. Průhledné obrázky se vynechají, aby neztratily průhlednost; bez úspory zůstane bajtově shodná kopie originálu.
- **PDF na text (0.4.0):** převod PDF s textovou vrstvou do UTF-8 `.txt` včetně české diakritiky, volitelných oddělovačů stránek a výběru rozsahu stránek; u naskenovaných PDF bez textové vrstvy zobrazí srozumitelnou poznámku.
- **Otevření PDF se známým heslem (0.4.0):** chráněné PDF lze otevřít heslem v editoru stránek i ve všech dávkových režimech a uložit kopii bez hesla. Heslo žije jen v paměti po dobu relace a nikam na disk se neukládá.

## 0.2.0 – 2026-12-30

Tři režimy převodu (RH-035, RH-036 a slučování z RH-037). Každý režim má vlastní seznam souborů a profily, Scribe si pamatuje naposledy použitý.

- PDF na obrázky: výstup JPEG nebo PNG a výběr stránek (všechny, jen první nebo rozsah, například `1-3, 7`).
- Složit do PDF: obrázky a celá PDF ve zvoleném pořadí do jednoho PDF, nebo z každého souboru vlastní PDF. Stránka je A4 s okrajem, nebo podle obrázku. Pořadí se mění přetažením, šipkami i klávesami Alt+šipky.
- Fotky se otočí podle údajů z fotoaparátu a vyplněná pole formulářů zůstanou vidět. Když některý soubor nejde použít, společné PDF nevznikne, dokud ho neodeberete.
- Vytáhnout obrázky: uloží obrázky vložené v PDF v původní velikosti. Obrázky menší než zvolená velikost (výchozí 100 px) přeskočí a opakovaný obrázek uloží jednou.
- Nové rozložení okna: vlevo režimy, uprostřed soubory, vpravo nastavení, výstup a hlavní tlačítko. Okno při větším měřítku Windows nejde zmenšit tak, aby se jeho části překrývaly.
- Profily, nastavení a zálohy z verze 0.1.0 fungují dál.

## 0.1.0 – 2026-12-26

První vydání (RH-007, RH-008): převod PDF na obrázky JPEG.

- Přidání souborů nebo celé složky tlačítkem i přetažením. Seznam ukazuje počet stránek, stav a důvod případné chyby.
- Každá stránka je samostatný obrázek. První se jmenuje podle PDF, další mají na konci `_2`, `_3` a tak dál.
- Vestavěný profil Energetické štítky (200 DPI, kvalita 90) a vlastní profily s rozlišením 36 až 1 200 DPI.
- Výstup se ukládá do nové složky s datem a časem vedle PDF nebo do zvolené složky, spolu s textovým záznamem dávky. Existující soubory se nepřepisují a zdrojová PDF se nemění.
- Poškozené, prázdné nebo heslem chráněné PDF skončí srozumitelnou chybou a ostatní soubory se převedou.
- Dávku lze zrušit. Při zavírání aplikace se RadimNexus zeptá, zda na ni počkat, nebo ji bezpečně přerušit.
- Vlastní profily a výstupní složka se zálohují a obnovují v Backup V2. Dosavadní plán automatických záloh běží dál bez Scribe; přidáte ho zaškrtnutím v Nastavení › Zálohování › Automatické zálohy a tlačítkem Uložit nastavení.
