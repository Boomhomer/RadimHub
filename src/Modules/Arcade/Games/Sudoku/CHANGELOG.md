# Changelog – Sudoku (Arcade)

Samostatná historie změn minihry **Sudoku** (`RadimHub.Arcade.Sudoku`), nezávislá na verzování platformy **Arcade** (`RadimHub.Arcade`).

## 0.4.0 – 2027-01-01

- **Samostatná knihovna a nezávislé verzování:** Sudoku vyčleněno do vlastního projektu `RadimHub.Arcade.Sudoku` se samostatným verzováním odděleným od platformy Arcade.
- **4 přepínatelná herní témata desky (`Vzhled ▾`):** *Obsidián (výchozí)*, *Teplý papír (NYT)*, *Půlnoční safír* a *Smaragdový stůl* s ambientní září na herním stole.
- **Plastická 3D deska a 60 FPS animace:** zaoblený vyvýšený rám se stínem, šachovnicové 3×3 sektory, svítící výběr buňky, rohové indikátory konfliktů, záblesk při tahu, světelná vlna při dokončení řádku/sloupce/bloku a nová vítězná karta.
- **Přepracovaný plovoucí picker, HUD, ikonová lišta a kruhové žetony:** směrový ukazatel k buňce, pilulkový přepínač `Číslo | ✎ Tužka`, vzdušné dlaždice `1–9` s počty v rohu, herní HUD s obtížností/chybami, vektorová ikonová lišta a 9 kruhových žetonů s pokrokovým prstencem.

## 0.3.0 – 2027-01-01

- **Plovoucí nabídka čísel u buňky:** odstraněn pravý panel *Číselník*, nahrazen vycentrovanou mřížkou a plovoucí 3×3 nabídkou čísel s přepínačem `Číslo | Tužka` a rychlým pravým klikem pro poznámky.

## 0.2.0 – 2027-01-01

- **Ruční nastavení a spuštění hry:** přípravná obrazovka *Nastavení hry* s výběrem režimu (Klasická hra / Denní výzva), obtížnosti na dlaždicích, volbou zobrazení stopek a návazností na rozehranou partii bez automatického spuštění.

## 0.1.0 – 2027-01-01

- **První vydání Sudoku:** 4 obtížnosti (*Lehká*, *Střední*, *Těžká*, *Expert*) s garantovaně jediným řešením, deterministická *Denní výzva*, 3×3 poznámky tužkou s automatickým čištěním, Undo/Redo, nápověda, pauza, klávesové zkratky a statistiky.
