# Changelog – Scribe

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
