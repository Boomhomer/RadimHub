# Rozcestník – nová vizuální identita „Kompas a cesta“ (B4)

Větev `feature/rozcestnik-kompas` z `main` `63c2e67`. Zadání schváleno 3. 12. 2026.

## Schválené zadání

- Logo a ikona Rozcestníku neodpovídaly stylu ostatních modulů. Abstraktní síť uzlů nebyla konkrétní
  předmět jako u Image Converteru, XML Feed Exploreru nebo Kalendáře a připomínala logo RadimHubu.
  Původní ikona v liště a trayi byla barevná bitmapa (modrá, zelená, žlutá) mimo náš styl.
- Ze šesti konceptů a pěti variant kompasu uživatel vybral **B4 Kompas a cesta**: číselník
  se čtyřmi značkami světových stran, jehla míří šikmo k cíli, z kompasu vede přerušovaná
  cesta ke špendlíku. Barvy zůstávají tyrkysové barvy Rozcestníku.
- Nový motiv nahradí velkou ilustraci (karta, hlavička sidebaru), pozadí i kompaktní značku.
- **Nahradí i ikonu v liště a trayi** (`Rozcestnik.ico`, `Rozcestnik.png`): tyrkysový zaoblený čtverec
  s bílým kompasem, kreslený ze stejného modelu.
- Podle designového standardu jeden model geometrie pro všechny režimy, žádné ručně
  kreslené PNG ani další sady souřadnic. Ostatní moduly se vizuálně nemění.
- Souhlas s commitem a pushem do `feature/rozcestnik-kompas` po ověřených blocích. Sloučení
  do `main` a vydání verzí vyžadují zvláštní schválení.

## Stav předání

**Implementace motivu B4 je hotová a ověřená na větvi `feature/rozcestnik-kompas`. Čeká na schválení
verzí a sloučení do `main`.**

- **Dokončeno:**
  - `src/Shared/VisualIdentity/CompassArtwork.cs`: jediný model `CompassGeometry.Default` (střed, poloměr,
    obruba, vnitřní kruh, značky světových stran, jehla, čep, špendlík) a renderer pro Hero, Background,
    Compact a ikonu (`DrawIcon`). Nahrazuje `ConnectionArtwork.cs` se sítí uzlů.
  - Motiv přejmenován `ModuleMotif.Connections` → `Compass` a `ModuleArtwork.Connections` → `Compass`.
    Karta na domovské stránce používá pro Rozcestník stejný rámec ilustrace jako ostatní moduly.
  - `AppIcon` Rozcestníku kreslí ikonu z modelu a skládá ji za běhu do .ico se snímky 16, 20, 24, 32,
    40, 48, 64 a 256 px. Tray dostává ostrou malou velikost. Soubory `Legacy/Resources/Rozcestnik.ico`
    a `Rozcestnik.png` jsou odstraněné včetně záznamů v `.csproj`.
  - Průsvitné režimy kreslí obrysy bez překryvu (značky mimo obvod, jeden obrys jehly, cesta oříznutá
    pod špendlíkem). Maximum krytí: Background 117–156, Hero 242–244, Compact 255.
  - `docs/MODULE_DESIGN_GUIDELINES.md`: popis modelu, ikony a nového motivu v tabulce akcentů.
- **Testy (3. 12. 2026, nově naměřené, Release):**
  - Sestavení celého `RadimHub.slnx` bez chyb a varování (všichni konzumenti `VisualIdentity`: Shell,
    Controls, Rozcestník, Image Converter, XML Feed Explorer, Kalendář).
  - `RadimHub.Tests --module-design`: 8/10. Nově prošly přepsané testy sdíleného modelu (střed, poloměr,
    jehla, značky a špendlík se promítnou do všech režimů), ořezu a hierarchie krytí při 100–200 %,
    kompaktní značky (jehla, čtyři značky a obvod rozlišitelné při každé velikosti, kontrast) a UI testy
    sidebaru, ikony v trayi a oddělení kresby od textu.
  - Selhání nesouvisející se změnou (rozbor diffu): „ImageConverter and fallback retain approved pixel
    baselines“ (dříve evidované, kresba Image Converteru a fallbacku se nemění) a „Sidebar width changed“
    v testu rozvržení (diff nemění šířku sidebaru, `ModuleLayoutTokens` ani rozvržení pracovní plochy).
  - `RadimHub.Tests --ui --only` pro profily, karty, zvýraznění artworku, dvě karty, navigaci a identitu
    v trayi: 5/6. Selhal kontrast karty Rozcestníku v hoveru ve světlém motivu (4,50). Jde o známou
    regresi z roadmapy, počítá se z barev textu a povrchu karty, které se nemění.
  - Test verzí 5/5.
- **Vizuální kontrola** (96 DPI, tmavý i světlý motiv): domovské karty, sidebar a pracovní plocha
  Rozcestníku, ikona 16–256 px včetně 16px varianty pro tray. Kompas je oddělený od textu, jehla
  a špendlík jsou čitelné, akcent odpovídá barvám Rozcestníku. Snímky jsou lokálně
  v `artifacts/rozcestnik-kompas/shots`. Vyšší DPI ověřují automatické testy vykreslení, ve skutečném
  okně neověřeno.
- **Návrh verzí k odsouhlasení:** Rozcestník 1.13.0 → **1.14.0** (nová vizuální identita a ikona),
  Shell 0.4.0 → **0.4.1** (karta a přejmenovaný motiv), RadimHub.Controls 0.1.0 → **0.1.1** (sidebar
  kreslí nový motiv). Image Converter, XML Feed Explorer a Kalendář se vizuálně nemění, nové vydání
  nepotřebují.
- **Doporučený další krok:** schválení verzí, sloučení do `main` a sestavení do `artifacts/current`.
  Na jiném počítači je potřeba nové sestavení.
