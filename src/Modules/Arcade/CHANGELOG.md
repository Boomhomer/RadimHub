# Changelog – Arcade

## 0.2.0 – 2027-01-01

Formát dat (`arcade.json` schéma 1) ani záloh Backup V2 se nemění.

- **Vlastní domovská obrazovka Arcade (`Výběr her`):** po otevření modulu se vždy zobrazí přehled statistik, karta **Sudoku** (včetně 3×3 náhledu, stavu dnešní výzvy a přímého návratu do případné rozehrané partie) a karty připravovaných miniher.
- **Ruční nastavení a spuštění Sudoku:** hra ani stopky se už nikdy nespouštějí automaticky při otevření modulu; před startem si hráč na obrazovce *Nastavení hry* vybere režim (Klasická hra / Denní výzva), obtížnost na interaktivních kartách s nejlepšími časy a herní pomocníky (včetně skrytí/zobrazení stopek) a hru spustí ručně, případně naváže na uloženou partii.
- **Vylepšený herní layout Sudoku:** čistá horní lišta s rychlou nabídkou `Možnosti ▾`, společně vycentrovaná mřížka 9×9 a kompaktní ovládací karta *Číselník* s ukazatelem postupu `X / 81` a responzivním přizpůsobením i pro `840×600`.

## 0.1.0 – 2027-01-01

První vydání modulu **Arcade** (sekce miniher v RadimNexusu) s plnohodnotným **Sudoku**.

- **Sudoku s garantovaně jediným řešením:** 4 úrovně obtížnosti (*Lehká*, *Střední*, *Těžká*, *Expert*) a deterministická **Denní výzva** podle aktuálního data.
- **Pohodlné ovládání:** klávesnice (`1–9`, šipky/`WASD`, `N` tužka, `Shift+1–9` rychlá poznámka, `Ctrl+Z`/`Ctrl+Y` Zpět/Znovu, `H` nápověda, `Mezerník`/`P` pauza, `Delete`/`Backspace` smazat) i dotykový číselník `1–9` s počtem zbývajících číslic.
- **Pomocníci a poznámky:** režim tužky (3×3 mřížka kandidátů v poli), automatické čištění poznámek při doplnění čísla, živé zvýrazňování řádku/sloupce/čtverce, shodných číslic i konfliktů, stopky s automatickým pozastavením a nápověda.
- **Průběh, statistiky a zálohy:** automatické ukládání rozehrané partie, statistiky výher, nejlepších časů a denní série v `Modules/Arcade/arcade.json` (schéma 1) včetně podpory **Backup V2**.
