# Archivist – AR-03-FIX a AR-04: první nativní modul

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi AR-05. Navazuje na [AR-03](ARCHIVIST_AR03.md), [audit](ARCHIVIST_AUDIT.md) a [matici parity](../migration/archivist/PARITY.md).

## 1. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně:

- **AR-03-FIX:** reprodukovat, opravit a doložit šest nálezů nezávislého review (AR03-RV-01 až 06). Otevřený vysoký nález blokuje dotčenou funkci v AR-04.
- **AR-04A:** nativní projekt WinForms vedle `Archivist.Data`, registrace pod stávající identitou Archivist bez duplicitní karty, vlastní identita a ikona. Model a soubory jen přes `Archivist.Data`.
- **AR-04B:** použitelná pracovní plocha: přehled katalogu, seznam, detail jen pro čtení, diagnostika, prázdné stavy, import s náhledem a potvrzením, nativní export. Bez nefunkčních tlačítek.
- **AR-04C:** katalog v profilu modulu, opětovné otevření, odmítnutí novějšího, poškozeného a zamčeného souboru, atomické uložení s kontrolou vnější změny. Zdroj a zpráva importu se nepřepisují.
- **AR-04D:** cílené testy, scénář v izolovaném profilu, 3 000 a 10 000 záznamů, vizuální kontrola, izolovaný kandidát `artifacts/ar04/candidate` se spouštěčem a vlastními daty.

**Není součástí:** galerie, editor, hromadné úpravy, Wishlist, mapy, tisk, dekódování obrázků, přejmenování souborů, Backup V2, merge do `main`, zveřejnění, `artifacts/current`, změna vydaných verzí, AR-05 a další, skutečná data, plošná regrese, RH-ID.

R1 a R2 zůstávají pracovním předpokladem, R3 vypnuté, R4 před AR-07, R5 neschváleno. Průběžné commity a push na pracovní větev jsou schválené.

## 2. AR-03-FIX

Všech šest nálezů se potvrdilo a je uzavřeno. Důkazy, opravy a zbytková omezení jsou v [kapitole 13 AR-03](ARCHIVIST_AR03.md#13-ar-03-fix--nálezy-nezávislého-review).

## Stav předání

**Hotovo:** AR-03-FIX, AR-04C (ukládání v datové vrstvě, 63 / 63 testů).

**Rozpracováno:** AR-04A a AR-04B.
