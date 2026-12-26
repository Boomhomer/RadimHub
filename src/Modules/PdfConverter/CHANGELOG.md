# Changelog – Scribe

## 0.1.0 – 2026-12-26

První vydání (RH-007, RH-008): převod PDF na obrázky JPEG.

- Přidání souborů nebo celé složky tlačítkem i přetažením. Seznam ukazuje počet stránek, stav a důvod případné chyby.
- Každá stránka je samostatný obrázek. První se jmenuje podle PDF, další mají na konci `_2`, `_3` a tak dál.
- Vestavěný profil Energetické štítky (200 DPI, kvalita 90) a vlastní profily s rozlišením 36 až 1 200 DPI.
- Výstup se ukládá do nové složky s datem a časem vedle PDF nebo do zvolené složky, spolu s textovým záznamem dávky. Existující soubory se nepřepisují a zdrojová PDF se nemění.
- Poškozené, prázdné nebo heslem chráněné PDF skončí srozumitelnou chybou a ostatní soubory se převedou.
- Dávku lze zrušit. Při zavírání aplikace se RadimNexus zeptá, zda na ni počkat, nebo ji bezpečně přerušit.
- Vlastní profily a výstupní složka se zálohují a obnovují v Backup V2. Dosavadní plán automatických záloh běží dál bez Scribe; přidáte ho zaškrtnutím v Nastavení › Zálohování › Automatické zálohy a tlačítkem Uložit nastavení.
