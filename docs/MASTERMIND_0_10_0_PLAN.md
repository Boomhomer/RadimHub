# Mastermind 0.10.0 — Rodokmen, Vennův diagram, Soustředné kruhy a Koláčový graf

## Cíl vydání

Rozšířit modul **Mastermind** o čtveřici nových specializovaných diagramových struktur v rámci čistého `.mmind` v9 a výměnného JSON v3 bez zásahu do sdílených projektů (`Shell`, `Core`, `Contracts`, `Controls`, `Backup`, `Restore`):

1. **Rodokmen (`Structure.FamilyTree`)**
   - Generace v přehledných vodorovných řádcích shora dolů.
   - Partneři (manželé) vedle sebe spojení vodorovnou spojnicí páru; společní potomci centrovaní pod středem spojnice páru.
   - Karta osoby s podporou portrétní fotky (`Picture`) a volitelných údajů narození a úmrtí (`BirthDate`, `DeathDate`, zobrazeno pod jménem např. `* 1954  † 2021`).
   - Kontextové menu (`Přidat partnera`) a kontextová sekce inspektoru **Rodokmen (osoba)** (`Narození`, `Úmrtí`, `+ Přidat partnera` / `Odpojit partnera`).

2. **Vennův diagram (`Structure.Venn`)**
   - Kořen jako nadpis nad diagramem, 2–4 průsvitné barevné překrývající se kruhy (`VennCircleGuide`).
   - Hlavní popisky kategorií nad/u vnějšího okraje kruhů, podtémata uvnitř nepřekryté oblasti vlastního kruhu.
   - Sdílené/průnikové položky (uzly propojené vztahem na 2+ kruhová témata nebo označené názvem/štítkem `Průnik` / `Společné`) umístěné do těžiště průniku kruhů; případná nadbytečná témata přehledně vpravo bez překryvů.

3. **Soustředné kruhy (`Structure.Concentric`)**
   - Kořen ve středu jako jádro, hlavní témata jako soustředná mezikruží směrem ven (`ConcentricRingGuide`), přerovnatelná pomocí `Alt+šipky`.
   - Podtémata rozložená přehledně kolem svého mezikruží s automatickým rozšiřováním poloměrů pro nulové překryvy.

4. **Koláčový graf (`Structure.PieChart`)**
   - Kořen jako nadpis nad grafem, hlavní témata jako barevné výseče (`PieSliceGuide`) s velikostí podle `WeightValue` (kladné reálné číslo, výchozí `1.0`).
   - Automatický výpočet procentních podílů (součet vždy přesně `100 %`), radiální vodicí čáry (`PieLeaderGuide`) k editovatelným popisným boxům mimo koláč bez překryvů a přímý výběr kliknutím na výseč.
   - Kontextová sekce inspektoru **Výseč koláčového grafu** (`Hodnota` + živý procentní podíl).

5. **Formát, výměnný JSON, galerie a šablony**
   - `.mmind` **v9** (zpětné načítání v1–v8 beze změny; striktní odmítnutí v9 struktur/polí v podvrženém archivu verze `< 9`).
   - Výměnný JSON **v3** (zpětné načítání v1 a v2 beze změny; serializace `birthDate`, `deathDate`, `partner`, `weight`).
   - Galerie struktur se 17 položkami ve 4 skupinách a vektorovými miniaturami všech 4 nových diagramů.
   - 4 nové vestavěné šablony (*Rodokmen*, *Vennův diagram*, *Soustředné kruhy*, *Koláčový graf*) — celkem **24 vestavěných šablon**.

## Mimo rozsah 0.10.0

- Vícebodové ručně lámané spojnice, plavecké dráhy (swimlanes), vlastní mřížky a počty sloupců matice, protisměrný cyklus.
- Vícelistový export / vícestránkový PDF export, XLSX/CSV export.
- Systémová asociace `.mmind` v Průzkumníku (vyžaduje zásah do Shellu).

## Akceptační kritéria

- Všechny 4 nové struktury mají nulové překryvy textových boxů i u složitějších dat a čisté zobrazení ve světlém i tmavém motivu.
- `Rodokmen`: více generací, páry vedle sebe, fotky a data narození/úmrtí, akce přidání a odpojení partnera i undo/redo.
- `Vennův diagram`: 2, 3 i 4 kruhy, průnikové položky v překryvu, žádný překryv textů.
- `Soustředné kruhy`: jádro + vrstvy ven, podtémata v prstencích, změna pořadí prstenců (`Alt+šipky`).
- `Koláčový graf`: přesný součet 100 %, editace hodnoty v inspektoru přepočte výseče, klik na výseč vybere uzel.
- `.mmind` v9 round-trip + odmítnutí v9 v podvrženém v8 archivu + načtení starších verzí.
- Výměnný JSON v3 round-trip + zpětná kompatibilita v1/v2.
- Všech 24 vestavěných šablon, export PNG/PDF/SVG i `PrintLayout` fungují bez chyby.
- Build `Release` bez varování a bez chyb, nová testovací sada `--mastermind-0100` a všechny regresní sady Mastermindu procházejí, vizuální kontrola skutečných snímků obrazovky bez závad.

## Předání

- **Větev**: `feature/mastermind-0.10.0` (vychází z `feature/mastermind-0.9.3` — obsahuje tedy i 0.9.3 *Práce s velkou mapou*).
- **Rozsah změn**: výhradně `src/Modules/Mastermind/*`, `tests/RadimHub.Tests/*` a tento plán (nulové zásahy do sdílených projektů).
- **Nové soubory**:
  - `src/Modules/Mastermind/Geometry.FamilyTree.cs`
  - `src/Modules/Mastermind/Geometry.Venn.cs`
  - `src/Modules/Mastermind/Geometry.Concentric.cs`
  - `src/Modules/Mastermind/Geometry.PieChart.cs`
  - `tests/RadimHub.Tests/Mastermind0100Tests.cs`
- **Build**: `dotnet build -c Release` — **0 upozornění, 0 chyb**.
- **Ověřené testovací sady** (vše `Release`):
  - `--mastermind-0100`: **3/3 PASS**
  - `--mastermind-093`: **3/3 PASS**
  - `--mastermind-092`: **3/3 PASS**
  - `--mastermind-091`: **3/3 PASS**
  - `--mastermind-090`: **4/4 PASS**
  - `--mastermind-dx`: **8/8 PASS**
  - `--mastermind-gs`: **5/5 PASS**
  - `--mastermind-gs-rf`: **4/4 PASS**
  - `--mastermind-dm`: **9/9 PASS**
  - `--mastermind-nc`: **6/6 PASS**
  - `--mastermind-backup`: **81/81 PASS**
- **Vizuální kontrola**: ověřeno 8 snímků obrazovky (`PrintWindow`) všech 4 nových diagramů ve světlém i tmavém motivu, 17-položkové galerie struktur, kontextového inspektoru pro Rodokmen i Koláčový graf a minimapy. Vše bez překryvů a s dostatečným kontrastem.
- **K rozhodnutí**: sloučení `feature/mastermind-0.10.0` (včetně `0.9.3`) do `main`, posun verze `RadimHub.Mastermind.csproj` na `0.10.0` + aktualizace changelogu/dokumentace a publikace do `artifacts/current` po zavření běžící instance aplikace.

