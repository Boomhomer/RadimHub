# Backup V2 – 08-FINAL: praktická kvalifikace a akceptace

Pracovní větev `feature/backup-v2`, výchozí HEAD 8414f2b, `main` 30c7c6e. Navazuje na [07B-CLOSE](BACKUP_FORMAT_V2_07B_CLOSE.md) a brány 08A/08B v [07B-FINAL](BACKUP_FORMAT_V2_07B_FINAL.md). Veřejný Shell dál používá V1.

## Schválené zadání

Zadání SPB-V2-08-FINAL vložil uživatel 13. 12. 2026. Spojuje původní 08A a 08B do jednoho pracovního balíku. Cílem je kandidát připravený k vydání a jednoznačný verdikt GO/NO-GO, ne nová implementační roadmapa. Rozsah je zmrazený podle AGENTS.md. Nezbytné opravy v rozsahu se dělají rovnou. Ruby staticky a nezávisle potvrdila 8d8fdee..b8036dd bez závažného blokátoru; dynamicky to neověřovala.

1. **08A – praktická kvalifikace:**
   - nový privátní syntetický profil s chráněným ACL v `artifacts/spb-v2-08-final/`;
   - inventura svazků, médií a SMB/UNC, kde každý zápis mimo pracovní kořen vyžaduje výslovně schválený cíl;
   - matice: místní NTFS na stejném i jiném svazku, přenosné médium, SMB/UNC, ZIP64 10 GiB a velká kolekce s obnovou a kontrolou obsahu, se stanovenými velikostmi;
   - měřit čas, paměť, I/O, pracovní prostor a důkazy, s rozpočtem po svazcích plus 2 GiB;
   - R13-F05 (síťové zámky, ztráta spojení, dlouhé I/O, rušení, zotavení);
   - fyzické DPI, monitory, přístupnost, české texty a Light;
   - nedostupné vybavení je NOT RUN, nikdy PASS.
2. **08B – uzavření a akceptace:**
   - brány P-01 až P-07 a GAP-01 až GAP-08, bez zakládání nových;
   - D03 a Q08 cíleně ověřit a navrhnout jejich přijetí, test nepřepisovat;
   - opravy P0/P1, P2 jen při ohrožení dat, bezpečnosti nebo akceptace;
   - úplná předvydávací regrese;
   - kandidát Release win-x64 s locked restore podle FIN-8a, s auditem hranic a publikovanou V1, bez `artifacts/current`.
3. **Jedno předání:**
   - tento dokument, ROADMAP;
   - commit a push logických bloků po cíleném ověření;
   - rozlišit autorské a nezávislé důkazy;
   - závěrečný report s verdiktem a návrhem verzí.

**Hranice:**
- žádný merge/PR, `main`, force push, vydání, změna verzí nebo changelogů;
- žádná veřejná aktivace V2, živá migrace, retence ani GC;
- žádný zásah do `artifacts/current`;
- žádné násilné odemykání ani plošný úklid;
- vydání a akceptační výjimky rozhoduje uživatel.

### Schválené prostředí (13. 12. 2026)

| Položka | Rozhodnutí uživatele | Stav |
|---|---|---|
| Jiný svazek | jediný cíl mimo pracovní kořen: nová prázdná `E:\RadimHub-08-test` (NTFS, pevný, jiný fyzický disk). Chráněné ACL, jen syntetická data, výsledky zůstávají jako důkaz | schváleno |
| Fyzické DPI 125–200 % | uživatel měřítko neměnil | NOT RUN, Light ověřit na 100 % |
| Přenosné médium, NAS/SMB | vybavení není připojeno | NOT RUN, ověřit jen odmítnutí: loopback UNC do pracovního kořene a seam typu svazku |
| Více monitorů, výpadek napájení | jen jeden monitor, žádný bezpečný testovací stroj | NOT RUN |

Inventura:
- pevné NTFS svazky C (systém, 19 GB volno, nepoužit), D (pracovní kořen), E (schválený cíl) a F (nepoužit);
- žádné přenosné médium ani síťové mapování;
- jeden monitor 2560×1440 na 96 DPI;
- dotaz na 8.3 přes `fsutil` vyžaduje správce.

## Stav předání

Rozpracováno: příprava prostředí a harnessu.
