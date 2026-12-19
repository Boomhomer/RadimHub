# Archivist – AR-05a: galerie, hledání a editor

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi dalších etap. Navazuje na [AR-04](ARCHIVIST_AR04.md) a [matici parity](../migration/archivist/PARITY.md). Nálezy review této etapy uzavírá [kapitola 11](#11-ar-05a-fix--nálezy-nezávislého-review), na AR-05b navazuje [vlastní dokument](ARCHIVIST_AR05B.md).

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

## 2. Závěr

**GO** pro AR-05a na syntetických datech. Všechny čtyři nálezy review AR-04 jsou uzavřené, galerie, hledání, editor, mazání i ukládání prošly, stejně jako průchod od čistého profilu po restart. Ostrá migrace zůstává **CONDITIONAL GO** (R1, R2, R5) a produkční vydání není schválené.

## 3. Co modul umí navíc proti AR-04

- **Galerie:** karty po 300 na stránku nebo rychlý seznam, řazení podle ID a data vytvoření, karty 80–140 %, výběr přes stránky, ovládání klávesnicí. Místo obrázku je kresba podle typu dokumentu, skutečné náhledy jsou AR-06a.
- **Hledání a filtry:** text bez ohledu na velikost písmen a diakritiku a deset filtrů, které jdou libovolně spojit a po jednom zrušit. V malém okně filtry zaberou místo galerie a tlačítko „Zobrazit (N)“ vede zpět.
- **Editor:** pět typů dokumentů, nový záznam, štítky s našeptáváním. Ukládá Ctrl+S nebo Ctrl+Enter, Esc končí. Neuložená změna se vždy zeptá: Uložit, Zahodit, Zůstat.
- **Mazání:** jeden záznam po potvrzení, které vyjmenuje dotčené kolekce, titulní záznamy a nerozhodnuté konflikty. Obrázky ani zdroj importu se nemažou.
- **Složka médií:** Katalog ▾ → Složka médií. Archivist si zatím jen pamatuje umístění a ukazuje, zda je dostupné.

## 4. Datová vrstva a kompatibilita

| Věc | Řešení |
| --- | --- |
| Schéma katalogu | Zůstává verze 1, žádná migrace. Katalogy z AR-03 a AR-04 se otevřou beze změny |
| Nová nepovinná část `removed` | ID smazaného záznamu, čas a dotčené kolekce, titulní záznamy a konflikty. Starší vývojová verze ji při uložení zachová, nový ID ale podle ní nehlídá |
| Konflikty po smazání | Nerozhodnuté vazby se nemění. Konflikt si do `removedCandidates` poznamená, že kandidát už není. Konflikt o ID s méně než dvěma zbylými kandidáty dostane stav `closed` |
| ID nového záznamu | Vyšší než kterékoli ID, které katalog kdy znal, včetně karantény, vazeb, klíčů obrázků a smazaných záznamů. Přidělí se až při uložení |
| Uložení | Změna vzniká na vlastní kopii načtené z disku, celý výsledek se znovu ověří a pak se katalog atomicky nahradí. `source.json` a `import-report.json` se nikdy nepřepisují |
| Místní nastavení | `workspace.json` v datech modulu: poslední katalog, vzhled galerie a složka médií pro každý katalog. Není součástí katalogu ani exportu. Poškozený soubor znamená výchozí hodnoty |
| Neobvyklá hodnota | Formulář ji jen popíše a nedovolí upravit, v katalogu zůstane přesně jak byla |

**Složka médií** musí být běžná složka na pevném disku počítače. Síť, odkaz (junction) a relativní cesta se odmítnou a platí dosavadní nastavení. Odpojená složka je stav, ne chyba, a nastavení zůstane. Disk se ptá na pozadí, takže okno ani dialog nečekají ani na disk, který neodpovídá.

## 5. Odchylky od 1.7.0

- **P-09:** „neúplné“ je další podmínka, nevypíná ostatní filtry.
- **P-12:** ID smazaného záznamu se už nepoužije znovu.
- **P-14:** poštovní údaje se ukládají s celým konceptem, ne hned po kliknutí.
- **P-07, obrázky:** chybějící obrázek se tvrdí jen s dokladem z importu a vždy jako stav při importu, ne dnešní. Jinak je stav „neověřen“.
- **P-07, kolekce:** nerozhodnutá vazba není členství, má vlastní filtr.
- **P-18:** nerozhodnuté vazby se při mazání nemění.
- **P-49:** místo automatického zápisu se ukládá výslovně.

## 6. Testy

Nově naměřeno 19. 12. 2026 v sestavení Release.

| Sada | PASS | FAIL | SKIP |
| --- | ---: | ---: | ---: |
| `RadimHub.Archivist.Tests` (73 z AR-04-FIX + 20 nových) | 93 | 0 | 0 |
| `--archivist` se snímky (10 z AR-04-FIX, 11 nových, 1 snímky) | 22 | 0 | 0 |
| `--archivist --volume`, 3 000 a 10 000 záznamů, dva běhy | 2 | 0 | 0 |
| `--archivist-published`, skutečné EXE kandidáta | 1 | 0 | 0 |
| `--radimnexus` | 50 | 1 | 0 |
| `--settings-modernization`, `--module-design`, `--settings-composition` | 9, 15, 14 | 0 | 0 |
| `--settings-shell`, `--memoir` | 7, 17 | 0 | 0 |

Jediné selhání je `UI RN-02.1` (klik myší na záložku po zrušeném tažení), shodné s AR-04-FIX, kde padalo i na [nezměněném základu](ARCHIVIST_AR04.md#výsledky-po-opravě). Záložky se v této etapě neměnily.

**Zdůvodnění rozsahu:** mimo Archivist se změnil jen dotaz Shellu na zavření modulu (`ShellComposition`) a podmíněný kód kandidáta. Proto běžely sady Shellu z AR-04-FIX, ne kompletní regrese.

**Průchod** (`Journey`): čistý profil → import → galerie → dva filtry a text → úprava a uložení → nový záznam → zahozený koncept → odmítnuté a potvrzené mazání → restart. Na konci se porovnává celý katalog: liší se přesně požadované změny a nic jiného.

## 7. Výkon

Samostatný čistý proces, aby paměť neobsahovala špičku importu. „Ticho“ je nejdelší doba, kdy okno neodpovídalo.

| Měření | 3 000 záznamů, 8 MiB | 10 000 záznamů, 27 MiB |
| --- | ---: | ---: |
| První otevření po startu / ticho | 1,4 s / 0,6 s | 2,5 s / 0,6 s |
| Výběr záznamu, medián / nejhorší | 16 / 29 ms | 13 / 27 ms |
| Stránka, posun, medián | 5 ms | 5 ms |
| Hledání, filtr, řazení, medián / nejhorší | 48 / 78 ms | 62 / 83 ms |
| Otevření editoru, poprvé / dále | 250 / 126 ms | 257 / 126 ms |
| Úprava s uložením, medián / ticho | 0,9 s / 0,2 s | 2,3 s / 0,2 s |
| Smazání, medián | 0,7 s | 2,2 s |
| Opětovné načtení | 0,4 s | 1,0 s |
| Import s analýzou | 3,2 s | 6,1 s |
| Paměť po otevření | 94 MiB | 237 MiB |
| Paměť po zahřátí → po 20 uloženích, 3 smazáních a 100 dotazech | 138 → 148 MiB | 379 → 381 MiB |
| Špička při importu / při ukládání | 381 MiB / 0,5 GiB | 1,2 GiB / 1,6 GiB |

Proti AR-04 (10 000 záznamů: otevření 0,9 s, ticho 133 ms, špička 1 194 MiB): otevření zde zahrnuje i první spuštění modulu v čerstvém procesu, v AR-04 už byl proces zahřátý. Srovnatelnější je opětovné načtení, 1,0 s a 146 ms. Špička importu se nezměnila.

## 8. Vizuální kontrola

Galerie, filtry, seznam, prázdný výsledek, editor všech pěti typů, chyba v poli, konflikt, mazání a složka médií, světlý i tmavý motiv, okna 840 × 600, 1280 × 860 a 1700 × 860. Měřítka 125, 150 a 200 % jsou **emulovaná** v jednom procesu: text v polích a v detailu při ní zůstává menší. Skutečný monitor s jiným měřítkem ověřen nebyl. Snímky jsou v `artifacts/ar05a/shots`.

**Vady nalezené a opravené při kontrole:** chybějící popisek „Název“ při prvním otevření formuláře, uříznuté texty karet ve větším měřítku, filtry vytlačující galerii v malém okně, ztráta textu psaného během načítání, úloha bez textu o dokončení.

## 9. Kandidát

- **Spuštění:** `artifacts/ar05a/run-candidate.cmd`. Vlastní data má v `artifacts/ar05a/data`, složka je prázdná. Zkušební exporty k importu jsou v `artifacts/ar05a/samples`.
- **Sestavení:** `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar05a/candidate`
- **Ochrana:** bez správného `RADIMHUB_AR05A_ROOT` skončí kódem 64 a nic nezapíše. Ověřeno pro chybějící, cizí i relativní cestu. Má vlastní identitu, neplete se s kandidátem AR-04.
- **Ověřeno na publikovaném EXE:** start spouštěčem, import skutečným dialogem, úprava a uložení tlačítky, čisté ukončení, nový start, shodný otisk katalogu. Test obchází jen systémové okno pro výběr souboru.
- `artifacts/current` se nezměnilo.

Složka `artifacts/` není v Gitu, na jiném počítači je potřeba kandidáta sestavit znovu.

## 10. Omezení

- **Skutečná data ověřena nejsou.** Vše běželo na syntetických datech.
- **Uložení velkého katalogu** trvá při 10 000 záznamech kolem 2 s a krátce potřebuje přes 1 GiB paměti. Je to cena za dvojí úplnou kontrolu. Okno přitom odpovídá. Rozbor a snížení jsou v [kapitole 11](#rv-05-paměť-a-čas-uložení).
- **Obnova celé aplikace** s rozepsaným záznamem: po AR-05A-FIX se odmítne, dokud uživatel koncept neuloží nebo nezahodí (RV-01). Data Archivistu součástí zálohy nejsou, to řeší AR-07.
- **Smazání nejde vzít zpět.** Obsah původně importovaného záznamu zůstává v `source.json`.
- **Součásti, poloha, směr a Wishlist** se v detailu ukazují a zachovávají, upravovat je v AR-05a nejde. Wishlist a přidávání součástí doplnila [AR-05b](ARCHIVIST_AR05B.md).
- Složka médií se zatím k ničemu nepoužívá, párování a náhledy jsou AR-06a.

## 11. AR-05A-FIX – nálezy nezávislého review

Zadání uživatele z 19. 12. 2026. Riziko ztráty dat nezůstalo otevřené žádné, které by bránilo AR-05b.

| Nález | Stav | Výsledek |
| --- | --- | --- |
| RV-01 Koncept při obnově | opraveno | Obnova se s rozepsaným záznamem nespustí |
| RV-02 Stav po zápisu | opraveno | Tři rozlišené výsledky, druhý záznam při opakování nevznikne |
| RV-03 Nestandardní štítky | zčásti vyvráceno testem, zčásti opraveno | Úprava jiných polí byla bezpečná, přidání štítku přepisovalo původní hodnotu |
| RV-04 Evidence médií | opraveno | Údaj z importu se už neukazuje jako dnešní stav |
| RV-05 Paměť a čas | opraveno v bezpečném rozsahu | Alokace −35 %, kontroly beze změny |

**RV-01.** Archivist se zapojil do stávající koordinace obnovy Shellu vedle ostatních editorů. S rozepsaným záznamem, otevřeným dialogem nebo běžícím uložením se obnova odmítne ještě před prvním zápisem a řekne proč. S čistou plochou Archivist po dobu obnovy zamrzne. Zrušení nebo selhání obnovy ho uvolní i s obsahem. Obnova na uložení nečeká, takže se vzájemně zablokovat nemohou.

**RV-02.** Byla to skutečná vada. Chyba ohlášená až po výměně souboru mohla vést ke smazání nového katalogu a chyba indexu po zápisu hlásila „Neuloženo“. Nyní platí:

| Výsledek | Význam | Co udělá editor |
| --- | --- | --- |
| Chyba před zápisem | Katalog je beze změny | Koncept zůstává |
| Zapsáno, pozdější chyba | Změna je na disku | Editor se zavře, nabídne se opětovné načtení |
| Nejisté | Nejde zjistit, zda výměna proběhla | Koncept zůstává, nový soubor se nikdy nemaže |

Opakované uložení po nejistém výsledku nejprve pozná, zda už je změna na disku. Pokud ano, druhý záznam nevytvoří. Pokud se koncept mezitím změnil, zůstane otevřený a hlášení řekne, že uložené je předchozí znění. Zrušení po zápisu výsledek nemění.

**RV-03.** Úprava jiných polí štítky nikdy neměnila, testy to nyní dokládají pro text s čárkami, číslo, objekt i smíšený seznam. Přidání štítku k hodnotě, která není seznam, ji ale bez varování nahradilo. Starý text s čárkami se teď převádí jen tlačítkem s popsaným dopadem, ostatní neobvyklé tvary se nemění vůbec.

**RV-04.** Filtr, karta i detail říkají „při importu nenalezen“ a dnešní stav uvádějí jako neznámý, i po změně složky médií. Původní evidence zůstává. Skutečné ověření je AR-06.

### RV-05: paměť a čas uložení

Stejná metoda před změnou i po ní, medián, samostatný proces (`--save-profile`).

| Měření | 3 000 před → po | 10 000 před → po |
| --- | ---: | ---: |
| Celé uložení | 582 → 528 ms | 1 703 → 1 538 ms |
| Alokováno | 230 → 145 MiB | 678 → 438 MiB |
| Špička soukromé paměti | 252 → 220 MiB | 733 → 695 MiB |
| Doba do provedení změny | 117 → 41 ms | 429 → 141 ms |

Dílčí náklady při 10 000 záznamech po úpravě: přísné čtení 220 ms a 82 MiB (dříve 254 ms a 181 MiB), kontrola a sestavení modelu 80 MiB, zápis do paměti 98 MiB, index 220 až 250 ms a 93 MiB, úplná kontrola složky 378 ms a 163 MiB (dříve 262 MiB). Vynechalo se druhé čtení téhož obsahu a opakované kopie názvů a bufferů. Zůstala druhá úplná kontrola výsledku, vynucený zápis na disk, atomická výměna i hlídání cizí změny. Právě ty tvoří většinu zbylého času.

**Zbylé okno souběhu.** Mezi posledním porovnáním totožnosti souboru a jeho přejmenováním je jediné volání systému. Když v tom okamžiku cizí program katalog vymění, Archivist to pozná až potom a ohlásí chybu ověření, ale cizí verze z toho okamžiku je ztracená. Windows takovou podmíněnou výměnu nenabízejí. Pro jednoho uživatele a místní disk je riziko přijatelné, dvě spuštěné instance aplikace hlídá zámek.

### Testy po opravě

| Sada, Release, 19. 12. 2026 | PASS | FAIL |
| --- | ---: | ---: |
| `RadimHub.Archivist.Tests` (93 původních, 4 nové) | 97 | 0 |
| `--archivist` se snímky a oběma objemy | 28 | 0 |
| `--settings-composition` včetně obnovy s konceptem | 15 | 0 |

Vložené chyby pokrývají selhání před zápisem, po výměně i po indexaci, nejistý výsledek a zrušení po zápisu. Ostatní sady Shellu se neopakovaly: v Shellu přibyl jen účastník obnovy. `UI RN-02.1` znovu neběžel, platí záznam z AR-05a.

V okně aplikace jsou časy při rozptylu měření stejné jako dřív: úprava s uložením 1,0 s a 2,5 s, opětovné načtení 0,4 s a 1,2 s. Zrychlení samotného uložení o 10 % se zde ztratí v ostatní práci. Špička celé práce klesla z 1,6 na 1,5 GiB u 10 000 záznamů.

## Stav předání

**Hotovo:** AR-04-FIX, celá AR-05a, bloky 01 až 06, a AR-05A-FIX. Projekt jde sestavit.

**Otevřené:** formální R1 a R2, R4 před AR-07, R5 před skutečnou migrací, případné RH-ID.

**Známé chyby:** v Archivistu žádné. Test myši v Shellu `UI RN-02.1` selhává nezávisle na Archivistu.

**Další krok:** [AR-05b](ARCHIVIST_AR05B.md), mezitím hotová.
