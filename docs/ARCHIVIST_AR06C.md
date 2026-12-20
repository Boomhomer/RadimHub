# Archivist – AR-06C: Tisk štítků a záznamů (P-43 až P-46)

Stav: **20. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `1ed0347737302cc0110388f8d6220e58f832a67a`.

Autorský verdikt: **CONDITIONAL GO**. Zbývá jediná podmínka, [fyzické přeměření zkušební strany](#7-fyzická-kontrola-not-run). První nezávislé review commitu `d677af8` skončilo NO-GO se třemi nálezy; všechny jsou [opravené](#9-ar-06c-review-fix) a čekají na opakované review. AR-06B-RV-03 nezávislé review uzavřelo. AR-07 není zahájena.

## 1. Schválený rozsah

- Dokončit AR-06B-RV-03: poškozená mapová dlaždice se pozná z celého obsahu, odstraní a nahradí.
- Nativní tisk přes `PrintDocument` na A4 v milimetrech, jedna geometrie pro náhled i tisk.
- P-43 nastavení štítků, P-44 výběr a náhled, P-45 stav „vytištěno“, P-46 tisk líce a rubu záznamu.
- Mimo rozsah: PDF generátor, nové šablony a tiskové profily, návrhář štítků, další mapové funkce, Backup V2, ostrá migrace.
- Rozhodnutí R3 platí beze změny; R1, R2, R4 a R5 zůstávají otevřené.

Pracovalo se výhradně se syntetickými daty. Verze modulu zůstává `0.0.0`, protože etapa není vydání.

## 2. Referenční audit (AR-06C-01)

Zdroj: `Boomhomer/Archivist` @ `fd444d55fcd99ce651bce45f0a8c3390479b8642`, `src/features/labels/` a `src/features/detail/modal.js`.

| Oblast | Chování 1.7.0, které je převzaté |
| --- | --- |
| Obsah štítku | ID a rok na jednom řádku, linka, místo, německý název. Bez místa nastoupí německý název. |
| Výchozí rozložení | 50 × 25 mm, 4 sloupce × 11 řádků, mezery a posun 0, vnitřní okraj 3,5 mm |
| Pomůcky pro řezání | Ořezové značky a tečkovaný obrys, obojí lze vypnout |
| Nastavení | `printSettings.labels` a `printSettings.typography` v katalogu |
| Stav | `label.status = "printed"` a `label.printedAt` |
| Tisk záznamu | Popis, pod ním líc a rub v rámečcích 148 × 105 mm; chybějící strana má v rámečku poznámku |

## 3. Implementace

| Část | Soubor | Účel |
| --- | --- | --- |
| Data a geometrie | `Archivist.Data/LabelPrint.cs` | Nastavení a jeho kontrola, mřížka A4, filtry, převody mm/DPI, zápis nastavení a stavu |
| Stránky | `UI/PrintSheet.cs` | Seznam prvků stránky v mm. Kreslí ho jediný `PrintPainter`, do náhledu i na tiskárnu |
| Tisková úloha | `UI/PrintJob.cs`, `UI/PrintFlow.cs` | Systémový dialog, kontrola A4 a okrajů tiskárny, odeslání ve vlastním vlákně, zrušení, české chyby |
| Stránka Tisk štítků | `UI/LabelPrintView*.cs`, `UI/PrintCanvas.cs` | Výběr, nastavení, náhled. V paměti je vždy jen jedna vykreslená strana |
| Tisk záznamu | `UI/RecordPrintDialog.cs` | Náhled A4, velikost originálu a DPI v tisku |
| Obrázky pro tisk | `ArchivistImageService.DecodeForPrintAsync` | Bezztrátové čtení originálu včetně otočení podle EXIF, originál jen pro čtení |
| Napojení | `UI/ArchivistWorkspace.Printing.cs` | Navigace, ochrana konceptů, zápis přes `CatalogStore.Commit` |

Chování, na kterém záleží:

- **Rozměry se nikdy nemění potichu.** Mřížka, která se na A4 nevejde, zablokuje tisk i uložení a napíše proč. Na tiskárně s velkým okrajem aplikace předem řekne, kolik stran by přišlo o text nebo obrázek.
- **Odeslání není vytištění.** Náhled, dialog ani úloha stav nemění. Po odeslání stránka nabídne potvrzení s přesným počtem; zrušení i chyba tiskárny nechají stav být.
- **Hromadná změna** se ptá s přesnými počty a zapíše se celá, nebo vůbec. Změna jednoho záznamu se neptá.
- **Rozpracované nastavení** přežije přechod na jinou stránku. Před otevřením jiného katalogu a před zavřením se aplikace zeptá.
- **Poškozený nebo chybějící obrázek** je pojmenovaný v dialogu ještě před tiskem.

### AR-06C-00: dokončení AR-06B-RV-03

`OsmMapTileService` dosud ověřoval jen hlavičku PNG. Nyní dlaždici celou dekóduje mimo UI vlákno. Poškozenou odstraní i s `.meta.json` a stáhne znovu. Pokud server sám vrací poškozená data, čeká se 1 minutu a prodleva se zdvojnásobuje až na 1 hodinu, takže nevzniká smyčka požadavků. Nález nezávislé review **uzavřelo**.

## 4. Odchylky od 1.7.0

| Odchylka | Důvod |
| --- | --- |
| Písmo je pevně Segoe UI | 1.7.0 umí vlastní TTF, které ale není součástí katalogu. Velikost, řádkování a řez se převádějí |
| Dlouhé místo a německý název se zalomí a nakonec zkrátí; počet zkrácených štítků je vidět | V 1.7.0 text přeteče do sousedního štítku |
| ID se nikdy nezkrátí. Když se nevejde celé, tisk výběru se zablokuje s důvodem | Štítek bez celého ID neplní účel |
| Neplatná mřížka tisk zablokuje | 1.7.0 jen varuje |
| Nastavení se ukládá tlačítkem | Stejné pravidlo jako u ostatních konceptů modulu |
| Tisk jde vždy v pořadí ID | Stejné pořadí v náhledu i na papíře |
| Zrušení označení zachová neznámé vlastnosti v `label` | 1.7.0 maže celý `label`; bez neznámých vlastností je výsledek stejný |
| Neplatná mez ID nevybere nic | Překlep nesmí vytisknout celý katalog |
| Menší obrázek se zvětší na rámeček 148 × 105 mm | Dialog přitom ukazuje skutečné DPI |
| Zkušební úsečka má koncové rysky | Snazší měření |

## 5. Testy (Release win-x64)

Výsledky původního předání, commit `d677af8`. Testy po opravách jsou v [kapitole 9](#9-ar-06c-review-fix).

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Archivist.Tests --only=AR-06C` | **11 / 11** |
| `RadimHub.Archivist.Tests --only=AR06B-RV` (včetně nového testu RV-03) | **4 / 4** |
| `RadimHub.Archivist.Tests --only=AR-06A` a `AR-06B` (dotčená obrazová a mapová vrstva) | **5 / 5** a **6 / 6** |
| `RadimHub.Tests --archivist --only=AR-06C` | **8 / 8** |
| Cílená regrese UI: AR-04A/B/C/D, AR-05A-03, AR-05A-FIX RV-01, AR-05B (koncepty, hromadné změny, rozvržení), AR-05C koncept, AR-06A galerie, AR06A-RV-04, AR-06B navigace a offline, AR06B-RV | **25 / 25** |
| `RadimHub.Tests --archivist-published` (skutečné EXE kandidáta) | **1 / 1** |

Co testy AR-06C pokrývají:

- **Geometrie:** převody, mřížka, mezery, posuny, stránkování, neplatná nastavení, okraje tiskárny 0 / 4,23 / 12,7 mm, shoda náhledu s tiskem do 2 bodů při 200 DPI.
- **Výběr a stav:** kombinace filtrů, obrácený rozsah, prázdný výběr, atomická změna, zachování ostatních metadat, cizí změna katalogu, restart.
- **Tisk:** zrušení v dialogu i během úlohy, nedostupná tiskárna, vybraný rozsah stran, odeslání a potvrzení.
- **Záznam:** líc a rub, bez rubu, poškozený a chybějící soubor, SHA-256 originálů beze změny, uvolnění souborů.
- **Skutečná fronta Windows:** tři úlohy do „Microsoft Print to PDF“. Strana má 210 × 297 mm a úsečka v ní **100,00 mm**.

Výkon se 3 000 záznamy: otevření 879 ms, přechod na další stranu 15,8 ms, filtr 36 ms, změna rozměru 9 ms. Po projití všech 69 stran paměť nevzrostla.

Vizuální kontrola proběhla v Light i Dark, 1280×860 i 840×600. Opraveno při ní: falešné varování o okrajích tiskárny, useknutý název řezu písma, značka aktuálního řádku a výška hlášení po odeslání v malém okně.

Neopakovalo se: výkonnostní testy AR-06A a AR-06B, kompletní regrese RadimHubu (AR-06C se sdílených částí Shellu nedotýká) a online dotaz na OSM.

## 6. Izolovaný kandidát

- **Spouštěč:** `artifacts/ar06c/run-candidate.cmd` (Release win-x64, self-contained, `-p:ArchivistCandidate=true`)
- **Ochrana:** bez správného `RADIMHUB_AR06C_ROOT` skončí kódem 64 a nic nezapíše; ověřeno pro chybějící, cizí i relativní cestu. Má vlastní identitu a zámek `.candidate.lock`.
- **Ověřeno na skutečném EXE:** import, uložení nastavení, otevření a zrušení systémového dialogu tisku Windows 11, tisk do souboru, potvrzení 44 štítků, restart se shodným katalogem, čisté ukončení.
- **Připravená data:** syntetický katalog „Sbírka“ se 130 záznamy. `P000001` má líc i rub, `P000002` nemá rub, `P000003` má líc záměrně poškozený, `P000004` chybějící soubory.

`artifacts/` není v Gitu. Na jiném počítači je potřeba kandidáta znovu sestavit a naplnit příkazem `RadimHub.Tests.exe --archivist-published artifacts/ar06c/run-candidate.cmd <složka>`; složka `data` musí být předtím prázdná. Zkouška na chvíli otevře okno aplikace a tiskový dialog.

## 7. Fyzická kontrola: NOT RUN

Na počítači jsou jen virtuální tiskárny a fyzický tisk nebyl povolen. Virtuální výstup nenahrazuje měření na papíře.

1. Spustit kandidáta a otevřít **Tisk štítků**.
2. Zvolit **Zkušební strana…** a skutečnou tiskárnu. Papír A4, měřítko 100 %, bez přizpůsobení stránce.
3. Změřit úsečku u spodního okraje. Vyhovuje **99 až 101 mm**.
4. Zkontrolovat, že číslované štítky sedí na použitý arch a nic u okraje nechybí.

## 8. Známá omezení

- Výchozí rozložení začíná u kraje papíru. Na tiskárně s okrajem kolem 4 mm by chyběl kousek prvního písmene; aplikace to předem ohlásí. Pomůže posun zleva o 1 mm.
- Měřítko vynucené ovladačem tiskárny aplikace nepozná, odhalí ho jen zkušební strana.
- Tiskárna bez formátu A4 je odmítnutá.
- Dvě ID, která se liší jen mezerami na krajích, neviditelnými znaky nebo zápisem diakritiky (NFC/NFD), vypadají na štítku stejně.
- V okně 840×600 je náhled celé strany malý. Čitelný je v režimu **Štítek** nebo **100 %**.

## 9. AR-06C-REVIEW-FIX

Navazuje na commit `d677af8`. Všechny tři nálezy byly potvrzené a opravené v příčině.

| Nález | Příčina | Oprava |
| --- | --- | --- |
| **RV-01**, vysoká: neaktuální výběr při tisku | Textový filtr se použije až po 180 ms. Příkazy mezitím četly starý výběr | Tisk, Zaškrtnout vše, Obrátit, Zrušit výběr, změna stavu, zaškrtnutí řádku a listování náhledem nejdřív dokončí čekající filtr (`LabelPrintView.Complete`) |
| **RV-02**, vysoká: zkrácené ID | Řádek s ID procházel stejným zkracováním jako ostatní texty | ID se už nezkracuje. `LabelPrintSource` ho změří písmem a geometrií tisku; když se nevejde, tisk zablokuje a stránku s useknutým ID ani nevytvoří |
| **RV-03**, střední: Unicode | Šířka se měřila v normalizovaném textu, ale řezal se původní řetězec | Jediný rozklad textu `PrintLetters` (NFC, celé grafémy) pro měření, zalomení, zkrácení i kreslení. Katalog se nemění |

Chování po opravě:

- **Neplatný nebo prázdný filtr** nevytiskne nic. Výslovně zaškrtnuté záznamy se tisknou i skryté filtrem, jak bylo schváleno.
- **Odeslaná úloha** má vlastní neměnný seznam. Pozdější změna filtru nebo zaškrtnutí nezmění ji ani potvrzení.
- **Důvod blokace** uvádí počet štítků, až tři příklady ID, zbývající a potřebnou šířku a co změnit. Je v náhledu i v Nastavení. Posuzuje se jen vybraný tisk a nastavení jde dál uložit.
- **Rok** ustupuje ID jako dřív. Pravidlo platí i pro zkušební stranu.

Související vady nalezené při autorské kontrole a opravené:

- Místo a německý název zkracuje na 30 znaků i datová vrstva (`LabelRecord.Short`). U více kombinačních znaků uměla oddělit znaménko od písmene. Limit zůstal, řez padne mezi celé znaky.
- Potvrzení vytištění rušilo i zaškrtnutí, která uživatel přidal až po odeslání. Další tisk by pak vzal celý filtr. Nyní se odškrtnou jen potvrzené záznamy.

### Testy po opravách (Release win-x64)

| Sada | PASS | FAIL | SKIP |
| --- | --- | --- | --- |
| Data `AR06C-RV` | 1 | 0 | 0 |
| Data `AR-06C` | 11 | 0 | 0 |
| Data `AR06B-RV`, `AR-06B`, `AR-06A` | 4, 6, 5 | 0 | 0 |
| UI `AR06C-RV` | 4 | 0 | 0 |
| UI `AR-06C` včetně snímků | 8 | 0 | 0 |
| UI cílená regrese: koncepty, cizí změna katalogu, rozvržení, mapa `AR06B-RV` | 9 | 0 | 0 |
| Skutečné EXE kandidáta | 1 | 0 | 0 |
| Fyzický tisk a měření pravítkem | **NOT RUN** | | |

- Čtyři nové UI testy bez příslušných oprav selžou, ověřeno jejich dočasným vypnutím.
- Virtuální tisk: strana 210 × 297 mm, úsečka 100,00 mm.
- Vzhled v Light i Dark, 1280×860 i 840×600, včetně nového hlášení o ID, je bez vad.
- Neopakovalo se: kompletní regrese, benchmarky AR-06A/B a online dotaz na OSM. Změny se týkají jen tisku.

Výkon se 3 000 záznamy, stejný počítač, rozsah tří samostatných běhů:

| Měření | Před opravou | Po opravě |
| --- | --- | --- |
| Otevření stránky | 989–1 021 ms | 925–988 ms |
| Přechod na další stranu | 18,8–19,6 ms | 16,8–17,5 ms |
| Filtr | 30–32 ms | 28–39 ms |
| Změna rozměru | 11–13 ms | 8–16 ms |

Rozdíly jsou v běžném rozptylu, kontrola ID tisk měřitelně nezpomalila.

Kandidát je znovu sestavený z opraveného kódu. Ověřeno odmítnutí bez `RADIMHUB_AR06C_ROOT` (kód 64), start, zrušení systémového dialogu, virtuální tisk, restart se shodným katalogem a čisté ukončení.

## Stav předání

- **Dokončeno:** AR-06C-00 až AR-06C-09 a AR-06C-REVIEW-FIX (RV-01 až RV-03), projekt jde sestavit.
- **Neověřeno:** fyzický tisk (kapitola 7) a skutečná data.
- **Další krok:** žádný v této etapě. Statické review tisku dokončilo [AR-09, kapitola 5](ARCHIVIST_AR09.md#5-statické-review-tisku-ar-06c) s jedním opraveným nálezem AR06C-RV-04. Fyzické přeměření zůstává NOT RUN.
