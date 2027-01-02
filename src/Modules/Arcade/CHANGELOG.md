# Changelog – Arcade

## 0.6.0 – 2027-01-02

Formát dat (`arcade.json` schéma 1, volitelná pole pro nové hry se zpětnou kompatibilitou) ani kontejner záloh Backup V2 se nemění.

- **Tři nové nezávisle verzované minihry (`0.1.0`):**
  - **Hledání min** (`RadimHub.Arcade.Minesweeper` `0.1.0`): 3 obtížnosti (*Začátečník* 9×9, *Pokročilý* 16×16, *Expert* 24×16), bezpečný první klik s 3×3 zónou, chord-click, vlaječky/otazníky, vlna odkrývání, plné ovládání myší i klávesnicí (včetně viditelného kurzoru na odkrytých polích) a nápověda.
  - **2048** (`RadimHub.Arcade.Game2048` `0.1.0`): mřížky `4×4` a `5×5`, plynulé 60 FPS klouzání a sloučení dlaždic, krok *Zpět* (včetně korektního návratu ze stavu výhry 2048 bez dvojího započítání), nekonečný režim, doporučený tah (*Nápověda*) a ovládání šipkami/`WASD` i tažením myší.
  - **Pexeso** (`RadimHub.Arcade.Memory` `0.1.0`): velikosti `4×4`, `6×4` a `6×6`, 4 sady vektorových motivů ze sdíleného katalogu 151 ikon, 3D horizontální otáčení karet, combo série, náhledová nápověda a plné ovládání myší i klávesnicí.
- **Sdílená vizuální knihovna a galerie 2×2:** společné vykreslování témat (*Obsidián*, *Teplý papír*, *Půlnoční safír*, *Smaragdový stůl*), vektorových ikon a komponent v `RadimHub.Arcade.Common` (`0.1.0`); domovská obrazovka Arcade zobrazuje všechny 4 hratelné hry v mřížce 2×2 s živými štítky verzí a přímým pokračováním rozehraných partií.
- **Ochrana rozehrané hry, férové rekordy a zálohy:** potvrzení před restartem nebo přepsáním rozehrané partie s odehranými tahy, rekordy se zapisují jen u her bez nápovědy (výhra se započítá vždy), jednotný pruh hlášení o chybě ukládání nad všemi obrazovkami a plná podpora ukládání, zpětné kompatibility a obnovy Backup V2 (*Sloučit* i *Nahradit*) pro všechny čtyři hry.

## 0.5.0 – 2027-01-01

Formát dat (`arcade.json` schéma 1) ani záloh Backup V2 se nemění.

- **Nezávislé verzování platformy Arcade a jednotlivých miniher:** hra **Sudoku** byla vyčleněna do vlastního projektu `RadimHub.Arcade.Sudoku` (`0.4.0`) s vlastním `CHANGELOG.md` a vlastní knihovnou, takže budoucí změny her i nově přidávané minihry se verzují zcela samostatně nezávisle na platformě Arcade.
- **Zobrazení verze hry v rozhraní:** na kartě hry na domovské obrazovce Arcade (`Výběr her`) i v hlavičce obrazovky *Nastavení hry* se nově zobrazuje aktuální verze samotné hry (např. `v0.4.0`).

## 0.4.0 – 2027-01-01

Formát dat (`arcade.json` schéma 1, volitelný klíč `boardTheme`) ani záloh Backup V2 se nemění.

- **4 přepínatelná herní témata desky (`Vzhled ▾`):** okamžité přepínání mezi motivy **Obsidián (výchozí)**, **Teplý papír (NYT)**, **Půlnoční safír** a **Smaragdový stůl** s ambientní radiální září na herním stole a uložením volby v nastavení modulu.
- **Plastická 3D deska a 60 FPS animace:** zaoblený vyvýšený rám s měkkým vrstveným stínem a horním odleskem, jemné šachovnicové odlišení 3×3 sektorů, svítící výběr buňky, rohové indikátory konfliktů, záblesk při tahu, světelná vlna při dokončení řádku/sloupce/3×3 bloku a nová vítězná karta.
- **Přepracovaný plovoucí picker:** směrový ukazatel (zobáček) mířící na střed vybrané buňky, vrstvený stín pod nabídkou, pilulkový přepínač `Číslo | ✎ Tužka`, vzdušné dlaždice `1–9` s počtem zbývajících v rohu a vektorové tlačítko `Smazat buňku`.
- **Herní HUD, vektorová ikonová lišta a kruhové žetony:** odznak obtížnosti/denní výzvy s ukazatelem chyb a gradientním postupem `X / 81`, 6tlačítková ikonová herní lišta pod deskou a 9 kruhových žetonů čísel `1–9` s pokrokovým prstencem.

## 0.3.0 – 2027-01-01

Formát dat (`arcade.json` schéma 1) ani záloh Backup V2 se nemění.

- **Plovoucí nabídka čísel u buňky:** po kliknutí do prázdné nebo upravitelné buňky se vedle ní (vpravo/vlevo bez zakrytí samotné buňky) otevře 3×3 nabídka čísel `1–9` ve stylu MS Office / MS Sudoku s počty zbývajících výskytů, přepínačem `Číslo | Tužka` a tlačítkem `Smazat buňku`.
- **Rychlé poznámky tužkou:** v režimu `Tužka` (otevřitelném i pravým kliknutím na buňku) zůstává nabídka otevřená pro pohodlné naklikání kandidátů a zvýrazňuje již zapsané poznámky; v režimu `Číslo` se po vložení automaticky zavře. Klávesové zkratky (`1–9`, šipky/`WASD`, `N`, `H`, `P`, `Delete`, `Esc`, `Ctrl+Z`/`Ctrl+Y`) zůstávají plně zachovány.
- **Vycentrovaný herní layout Sudoku:** odstraněn postranní panel *Číselník* — hrací mřížka 9×9 je větší a čistě vycentrovaná, nad ní je ukazatel postupu `X / 81` a pod ní tenký 6tlačítkový akční panel (`Tužka`, `Smazat`, `Zpět`, `Znovu`, `Nápověda`, `Restart`) s přehledovým proužkem zbývajících číslic `1–9`.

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
