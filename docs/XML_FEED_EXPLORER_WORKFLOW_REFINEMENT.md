# XML Feed Explorer – zjednodušení pracovních postupů

Pracovní větev: `feature/xml-feed-explorer-workflow-refinement` (z `main` 57ab4e3).

## Cíl

Modul je funkčně bohatý, ale některé úkony a rozvržení nejsou uživatelsky přívětivé: obrazovky jsou
přeplněné tlačítky, postupy mají zbytečné kroky a na povrchu je mnoho technických údajů. Etapa má
modul zjednodušit a zrychlit běžnou práci, bez nové synchronizační služby a bez integrace SharePointu.

## Schválené zadání

Uživatel schválil všechny body níže (2. 12. 2026). Podnětem byl seznam XML-01 až XML-09 z praktického
testování; ten sloužil jako vstup, závazné je toto zadání.

1. **Rozbalovací seznamy (XML-06).** Ve sdíleném `FluentComboBox` zůstává po najetí myší fajfka u
   položky, nad kterou kurzor přejel. Fajfka musí být jen u skutečně vybrané položky.
2. **Mapování.**
   - Jednou akcí „Uložit a indexovat“, editor zůstane otevřený s průběhem (XML-07).
   - „Chybí cesta“ nesmí blokovat ověření u polí, která ve vybraném snapshotu jen nejsou přítomná;
     označení musí být srozumitelné (XML-05).
   - Záznamová cesta a výběr snapshotu: méně opakování, výchozí je nejnovější snapshot s automatickou
     analýzou, starší snapshot jako pokročilá volba (XML-03).
   - Hromadné přijetí jistých návrhů vazeb.
3. **Produktová karta s historií.** Detail produktu má záložku Historie, která se načte sama za výchozí
   období a ze všech feedů, kde se EAN vyskytuje. Hledání podle EAN bez zbytečných dialogů (XML-01).
4. **Jednotné ovládání analýz a detailů (XML-02).**
   - Méně tlačítek pod tabulkami: dvojklik otevře detail, kontextová nabídka nese další akce,
     Ctrl+C kopíruje, místo stránkování Zpět/Další dočítání při posunu.
   - Zrušení jen ve stavovém řádku a v Úlohách, na kartě pouze během běhu.
   - Technické údaje (GUID, hash, relace) pod „Podrobnosti“, lidský stavový řádek, relace analýzy se
     uvolňuje sama.
5. **Feed jako pracovní kontext a Přehled jako fronta práce.**
   - Feed vybraný v Knihovně se přenáší jako předvyplněný rozsah do ostatních sekcí.
   - Přehled ukazuje feedy, které potřebují pozornost, s jedním tlačítkem dalšího kroku.
6. **Limity délky hodnot (XML-09).** Analýza struktury změří nejdelší hodnotu každé cesty, editor ji
   ukáže a navrhne limit. Politiku při překročení limitu (zastavit indexaci, nebo hodnotu vynechat
   s hlášením) rozhodne uživatel před implementací.

Odloženo: **XML-04** (vazby mimo hlavní záznam, např. kategorie v samostatné větvi spojené podle id).
Jde o novou funkci jádra mapování, workeru i indexace; vrátíme se k ní u konkrétního feedu.
XML-08 je již hotové.

## Pravidla etapy

- Práce po blocích v uvedeném pořadí, po ověření každého bloku commit a push do pracovní větve
  (souhlas uživatele platí jen pro tuto větev).
- Merge do `main` až po review a výslovném souhlasu.
- Verze modulů se zvyšují až při schváleném vydání.
- Testy pracují jen se smyšlenými daty v dočasných složkách.

## Stav předání

### Blok 1 – rozbalovací seznamy (dokončeno)

- Příčina: otevřený nativní seznam posouvá `SelectedIndex` za kurzorem myši. `FluentComboBox` kreslil
  fajfku podle `SelectedIndex`, takže ji dostávala položka pod kurzorem a položky, přes které kurzor
  přejel, si ji ponechaly až do dalšího překreslení.
- Oprava v `src/Shared/Controls/FluentComboBox.cs`: při otevření se zapamatuje potvrzená položka
  a fajfka se během otevření kreslí jen u ní (`CheckedIndex`). Zvýraznění pod kurzorem zůstává.
  Zavřený seznam se chová beze změny.
- Testy (nově naměřené, Release):
  - `RadimHub.Tests --fluent-combo` (nový `FluentComboBoxTests`, zařazen i do `--ui`): 2/2. Test najede
    myší na položku otevřeného seznamu a kontroluje pixely fajfky. Se starou podmínkou kreslení selže.
  - `RadimHub.Tests --fluent-controls`: 3/3, vzhled otevřeného seznamu v obou motivech beze změny.
  - `RadimHub.Tests --module-design`: 9/10. Neúspěšný „Artwork: ImageConverter and fallback retain
    approved pixel baselines“ je známé nesouvisející selhání (viz `docs/KALENDAR.md`); oprava kreslení
    artworku nemění.
  - Sestavení celého `RadimHub.slnx` v Release bez chyb a varování (všichni konzumenti sdíleného prvku).
- Rozsah: změněná je jen cesta kreslení položek otevřeného seznamu, společná pro všechny moduly.
  Proto stačí test sdílené logiky a vizuální kontrola; UI testy jednotlivých modulů se nespouštěly.
- Vizuální kontrola: `docs/evidence/xml-feed-explorer-workflow-refinement/block1-combo-hover.png`.
- Verze: při vydání odpovídá opravě `PATCH` u `RadimHub.Controls` (nyní 0.1.0).

### Celkově

- Dokončeno: blok 1.
- Zbývá: bloky 2–6.
- Sestavení pro `artifacts/current` se zatím neaktualizovalo; na jiném počítači stačí běžný build.
- Doporučený další krok: blok 2 – mapování (Uložit a indexovat s průběhem, neblokující „Chybí cesta“).
