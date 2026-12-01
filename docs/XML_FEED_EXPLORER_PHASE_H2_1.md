# XML Feed Explorer H2.1

## UX-019 – Využitelná plocha mapovacího editoru

V sestavení 0.3.0 se rovnoměrně dělila šířka zdrojového a cílového panelu.
Strom však začínal o 60 px níže než tabulka. Výšku mu zabíral samostatný
řádek hledání, panel nástrojů a vnitřní odsazení levé záložky. Dole končil
strom o 29 px výše kvůli poli úplné cesty. Společná hlavička a náhled navíc
vyčleňovaly pracovní ploše méně místa.

Záznamová cesta a jmenné prostory mají společný řádek a počet záznamů sdílí
řádek se stavem konceptu. Hledání je vedle nástrojů stromu a při zúžení se
zalomí. Akce **Použít jako záznam** a **Skrýt text()** jsou v kontextové
nabídce stromu. Rozložení zarovnává přímo okraje stromu a tabulky, také při
zobrazení ukázky, hledání nebo změně šířky.

Nový prostor vychází z poměrů 50:50 pro šířku panelů a 78:22 pro výšku
mapování a náhledu. Náhled lze zvětšit příčkou nebo sbalit. Ve velmi nízkém
okně se náhled dočasně sbalí a lze ho znovu otevřít tlačítkem. U nastavení
z 0.3.0 se při prvním načtení upraví jen poměr výšek pod 75 %, který by
jinak vyhradil příliš mnoho místa náhledu. Zachovají se šířky, volby viditelnosti,
ostatní nastavení a následné uživatelské změny poměru.

### Naměřené klientské plochy

| Sestavení a scénář | Strom | Tabulka cílů | Rozdíl horních / spodních okrajů | Hlavní plocha / pracovní prostor |
| --- | ---: | ---: | ---: | ---: |
| 0.3.0, okno 1366 × 768 | 595 × 76 px | 655 × 165 px | 60 / 29 px | 286 / 441 px (65 %) |
| 0.3.1, okno 1366 × 768 | 623 × 249 px | 659 × 253 px | 2 / 2 px | 397 / 517 px (77 %) |
| 0.3.0, maximalizováno | 880 × 261 px | 940 × 350 px | 60 / 29 px | 471 / 721 px (65 %) |
| 0.3.1, maximalizováno | 908 × 468 px | 944 × 472 px | 2 / 2 px | 616 / 797 px (77 %) |
| 0.3.1, filtrovaná ukázka, maximalizováno | 908 × 426 px | 944 × 430 px | 2 / 2 px | 616 / 797 px (77 %) |
| 0.3.1, nastavení z 0.3.0, 1366 × 768 | 583 × 249 px | 699 × 253 px | 2 / 2 px | 397 / 517 px (77 %) |
| 0.3.1, nastavení z 0.3.0, maximalizováno | 851 × 468 px | 1 001 × 472 px | 2 / 2 px | 616 / 797 px (77 %) |
| 0.3.1, vlastní poměry 44:56 a 69:31, 1180 × 720 | 479 × 128 px | 634 × 132 px | 2 / 2 px | 318 / 469 px (68 %) |
| 0.3.1, maximalizováno se skrytým náhledem | 925 × 649 px | 944 × 653 px | 2 / 2 px | 797 / 797 px (100 %) |

Měření čte klientské obdélníky živého stromu a tabulky na obrazovce.
Zahrnuje záhlaví tabulky. Zbývající 4 px ve výšce odpovídají 2 px na
každém okraji. Při výpočtu procenta je v pracovní výšce i dělicí příčka.
Windows měl rozlišení 1920 × 1080, pracovní plochu 1920 × 1032 a škálování
96 DPI. V běžném režimu mělo testovací okno 1366 × 768. WinForms při
maximalizaci hlásil 1936 × 1048 včetně neviditelného okraje okna.

## UX-021 – Zdrojové uzly s vazbou

Editor při každé změně konceptu odvodí označení z jeho běžných vazeb a
produktových parametrů. Překlad relativních selektorů používá existující
`MappingRules.FieldPaths` a `MappingRules.ParameterPaths`. Oba režimy
stromu porovnávají kanonickou cestu včetně jmenného prostoru. Opakované
výskyty téže cesty sdílejí indikaci strukturální vazby.

Zelená fajfka a text doplňují symbol typu a násobnost uzlu. Tooltip uvádí
všechny názvy cílů, včetně pojmenovaných parametrů. Vazba k jednomu poli
nevylučuje další využití zdroje, například pro jinou složku rozměrů.

Výchozí volba **Skrýt namapované** je vypnutá. Při zapnutí zůstanou vidět
namapovaní rodiče, kteří zpřístupňují dosud nenamapované elementy či atributy.
V ukázce zůstane dostupný i omezený výřez, jehož úplný obsah není doložený.
Filtr má stejná pravidla při rozbalování i hledání a ukládá se s rozložením.
Samostatný Prohlížeč XML používá stejnou komponentu stromu bez mapovacího
kontextu.

## Ověření a vydání

- Syntetický scénář H2.1 ověřuje otevření konceptu, živé změny vazeb,
  dva cíle z jednoho elementu, parametry, jmenné prostory, opakované
  výskyty, filtrování a hledání, práci s oběma příčkami, náhled a restart.
- Regrese mapování kontroluje navazující návrhy vazeb, potvrzené revize,
  náhled a strukturální změny. Regrese H1 pokrývá sdílený strom v
  samostatném Prohlížeči XML.
- Rozhraní testoval automatizovaný běh skutečného publikovaného Shellu
  s izolovanými syntetickými daty. Testy příček a drag-and-drop používají
  události WinForms. Proběhla vizuální kontrola pořízených snímků v obou
  motivech. Samostatné ruční ovládání myší, fyzické vyšší DPI, celá sada
  RadimHubu a historické benchmarky nebyly součástí ověření.
- Změna se vydává jako PATCH modulu XML Feed Explorer 0.3.1. Oprava
  rozložení a stavová indikace využívají stávající mapovací kontrakty,
  takže ostatní komponenty nepotřebují nové vydání.

[Snímky rozhraní](evidence/xml-feed-explorer-phase-h2-1/README.md)
