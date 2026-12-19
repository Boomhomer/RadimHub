# Archivist – AR-05a: galerie, hledání a editor

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi dalších etap. Navazuje na [AR-04](ARCHIVIST_AR04.md) a [matici parity](../migration/archivist/PARITY.md).

## 1. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně. Předchází mu oprava čtyř nálezů review AR-04, [kapitola 10](ARCHIVIST_AR04.md#10-ar-04-fix--nálezy-nezávislého-review).

- **AR-05A-01:** galerie karet nad stávající pracovní plochou, stránky po 300, řazení, velikost karet 80–140 %, výběr podle ID i přes stránky, klávesnice (P-01 až 03, P-05).
- **AR-05A-02:** hledání a filtry jako testovatelná datová vrstva. Neznámý stav obrázku a nevyřešená vazba importu se nevydávají za jistotu (P-02, P-06 až 09).
- **AR-05A-03:** detail, nový záznam a editor pěti typů na konceptu jednoho záznamu, bezpečné uložení, žádná ztráta skrytých a neznámých údajů (P-11 až 14, P-16, P-19, P-49).
- **AR-05A-04:** smazání jednoho záznamu s potvrzením a dopadem na sbírky (P-18).
- **AR-05A-05:** volba složky médií jako nastavení katalogu mimo přenosná data, bez zápisu do ní (P-38).
- **AR-05A-06:** testy dat a UI, výkon pro 3 000 a 10 000 záznamů, vizuální kontrola, izolovaný kandidát `artifacts/ar05a/candidate`.

**Není součástí:** AR-05b/c, AR-06 až AR-09, náhledy a nahrávání obrázků, mapy, správa štítků, hromadné úpravy, editace součástí dokumentu, SQL, WebView2, nová hierarchie dat, Backup V2, merge do `main`, `artifacts/current`, změna vydaných verzí, RH-ID, skutečná data.

R1 a R2 zůstávají pracovním předpokladem, R3 vypnuté, R4 před AR-07, R5 neschváleno. Průběžné commity a push na pracovní větev jsou schválené.

## Stav předání

Hotovo AR-05A-01/02 (galerie, výběr, hledání, filtry, místní vzhled) a celá datová vrstva etapy. Datové testy 93/93, UI testy Archivistu 14/14 včetně snímků. Zbývá editor, nový záznam a mazání v UI (03/04), volba složky médií a kvalifikace (05/06). Projekt jde sestavit.
