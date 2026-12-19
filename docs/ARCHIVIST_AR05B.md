# Archivist – AR-05b: kolekce, Wishlist, štítky, místa a hromadné úpravy

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi dalších etap. Navazuje na [AR-05a](ARCHIVIST_AR05A.md) a [matici parity](../migration/archivist/PARITY.md).

## 1. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně. Předchází mu [AR-05A-FIX](ARCHIVIST_AR05A.md#11-ar-05a-fix--nálezy-nezávislého-review).

- **Kolekce:** vytvoření, úprava, smazání, členství jednoho i vybraných záznamů, titulní záznam. Zachovat ID, pořadí a vazby. Nerozhodnuté členství odlišit a nepřepisovat. Smazání nemaže dokumenty ani soubory a předem ukáže dopad.
- **Wishlist, štítky a místa:** pole, filtry a přechody stavu, přehled, hledání a úpravy v rozsahu parity s dopadem na záznamy. Žádné automatické slučování podobných názvů.
- **Součásti dokumentů:** podle datového kontraktu a parity, bez mazání obrázků, map a správy souborů AR-06.
- **Hromadné operace:** výběr přes stránky, jasně rozlišené vybrané, stránka a všechny výsledky, náhled počtu a dopadu, potvrzení, bezpečné zrušení, jeden atomický zápis.
- **Společné:** diakritika, Fluent prvky, oba motivy, klávesnice, DPI, malé okno. Schéma katalogu zůstává 1. Zdroj importu, report a neznámá data se nemění.
- **Kvalifikace:** cílené testy, objem 3 000 a 10 000 záznamů s hromadnou operací, vizuální kontrola, izolovaný kandidát `artifacts/ar05b/candidate`.

**Není součástí:** AR-05c, AR-06 až AR-09, nové funkce mimo paritu, merge do `main`, `artifacts/current`, změna vydaných verzí, skutečná data. R1, R2 a R5 zůstávají otevřenými podmínkami ostré migrace.

### Rozsah proti roadmapě

| Položka | Rozhodnutí |
| --- | --- |
| P-15, P-17, P-20 až P-30 | Součást etapy |
| P-10 přidání obrázků přetažením a obrázek strany z P-15 | Odloženo do AR-06a. Bez správy a náhledů obrázků to nejde udělat a zadání AR-06 výslovně vylučuje |
| Odebrání, přejmenování a řazení součástí | Neprovedeno. 1.7.0 to neumí a audit to vede jako [neschválenou novinku](ARCHIVIST_AUDIT.md#11-upravený-plán-ar-03-až-ar-09), zadání je podmiňuje schváleným rozsahem |

## Stav předání

**Hotovo:** datová vrstva kolekcí, Wishlistu, štítků, slovníku míst, součástí a hromadných úprav, `RadimHub.Archivist.Tests` 114/114. **Zbývá:** ovládání v okně modulu, testy UI, objem, vizuální kontrola, kandidát a závěrečný report. Projekt jde sestavit.
