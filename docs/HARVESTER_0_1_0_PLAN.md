# Harvester 0.1.0 – první samostatná verze

**Stav:** 31. 12. 2026 Radim rozhodl, že Harvester stahuje sám a FileDownload zůstane odděleným projektem, dokud se všechno nepřenese. Rozsah, testy a rozvržení okna níže **čekají na schválení**, nic se neprogramuje.
**Nahrazuje** velké etapy HV-02 až HV-11 z [původní roadmapy](HARVESTER_ROADMAP.md) malými použitelnými verzemi. Ostatní dokumenty zůstávají jako podklad.

## 1. Záměr

Vložíš tabulku z Excelu, Harvester ji zkontroluje, stáhne, co už umí, a u každého produktu ukáže výsledek. Nepotřebuje Python ani složku FileDownloadu.

Weby se přenášejí po skupinách. Dokud web v Harvesteru není, produkt se označí jako nepodporovaný a stáhneš ho FileDownloadem jako dosud. Oba programy na sobě nezávisí.

## 2. Rozsah 0.1.0

### Co stáhne

| Zdroj | Poznámka |
| --- | --- |
| **EPREL** | Štítek jako JPG a český infolist v PDF |
| **Přímé odkazy na obrázky** | Odkaz, který vrátí přímo obrázek |
| **21 obchodů na Shoptetu** | Celá galerie v plném rozlišení, například Aligator, Armodd, Bissell, Evolveo, Remoska, Salente a Swissten |

Shoptet je první, protože má jedno společné pravidlo pro nejvíc obchodů a podle katalogu nepotřebuje prohlížeč ani přihlášení.

### Co umí okno

| Část | Popis |
| --- | --- |
| **Vložení** | Ctrl+V z Excelu, sloupce SORT_KOD, EPREL a libovolný počet URL. Nuly na začátku kódů zůstanou, u odkazu schovaného pod textem se použije skutečná adresa. Další vložení řádky přidá. |
| **Kontrola** | Neplatný odkaz, neplatné číslo EPREL, řádek bez odkazu i EPREL. Řádky se stejným SORT_KOD se spojí v pořadí tabulky. Dvě různá čísla EPREL u jednoho kódu: vybereš jedno. |
| **Nepodporované weby** | Produkt s nepodporovaným odkazem se celý přeskočí, aby se jeho obrázky nečíslovaly ve dvou programech. Tlačítko zkopíruje tyto řádky jako tabulku, kterou vložíš do INPUT.xlsx. |
| **Stažení** | Průběh po produktech a tlačítko Zrušit. Co se stáhlo před zrušením, zůstane. |
| **Výsledky** | Hotovo, Částečně nebo Chyba s důvodem. Chybějící hlavní obrázek je vždy vidět. Otevření složky. |
| **Opakování** | Neúspěšné a částečné produkty se stáhnou znovu celé do nové složky, aby názvy odpovídaly pořadí. |
| **Uchování** | Seznam a poslední výsledky přežijí zavření. Seznam a nastavení jsou v Backup V2, stažené soubory ne. |
| **Nastavení** | Výstupní složka |
| **Vzhled** | Schválená [grafika s bednou](HARVESTER_ARTWORK.md), světlý i tmavý motiv |

### Obrázky a názvy

- Fotky jako ve FileDownloadu: JPG, delší strana nejvýš 1000 px, oříznutý bílý okraj.
- Pořadí určuje tabulka, ne rychlost stahování: `ID.jpg`, `ID_1.jpg`, `ID_2.jpg`. Místo nestaženého hlavního obrázku zůstane volné.
- Složky `el_stitky` a `infolisty` zůstávají stejné.

## 3. Další verze

| Verze | Obsah |
| --- | --- |
| **0.2.0** | Shopify a další běžné platformy, 46 zdrojů. 12 ze 17 adres Shopify dnes FileDownload načítá v režimu Chrome, řešení se nejdřív ověří. Otevření INPUT.xlsx. |
| **0.3.0 a další** | 165 zdrojů s vlastní galerií značky, po skupinách podle toho, které používáš nejčastěji |
| **Nakonec** | Cloudová úložiště, zdroje s prohlížečem nebo přihlášením. Chromium se přidá až s verzí, která ho opravdu potřebuje. |

Až budou přenesené všechny weby, které používáš, FileDownload skončí. Nová doména se do té doby přidává do FileDownloadu. Jakmile je její platforma v Harvesteru, může se přidat rovnou tam.

Odložené nápady: historie běhů, opakování jen štítku nebo infolistu, ruční přiřazení sloupců, úprava buněk v seznamu, předávání výsledků do Prismu a Synapse.

## 4. Technické řešení

- Nový projekt `src/Modules/Harvester`, bez nové knihovny a bez SQLite.
- Obrázky stahuje, upravuje a ukládá stávající ImageDownloading a ImageProcessing. Názvy tvoří FileNaming.
- Pravidla webu jsou oddělená od okna, takže nový obchod na známé platformě znamená záznam v seznamu a test.
- Pravidla se přepisují podle chování FileDownloadu. Přihlašovací údaje ani jiný soukromý obsah se do veřejného repozitáře nepřenášejí.

**Změny ve společných částech**, schválením rozsahu se povolují jen tyto:

1. ImageDownloading: nová metoda pro stažení stránky a PDF se stejnou ochranou a limity jako u obrázků. Dnes umí jen obrázky. Stávající chování pro Synapse a Prism se nemění.
2. Shell: registrace modulu a jeho zálohy, odebrání neaktivní karty.

FileDownload se nemění.

## 5. Postup

| Blok | Obsah | Náročnost |
| --- | --- | --- |
| 1 | Zkouška EPREL a tří obchodů skutečným připojením z Windows. Když je některý web odmítne, rozsah se upraví, než vznikne zbytek. | 2/10 |
| 2 | Tabulka, kontrola, EPREL, přímé odkazy, Shoptet, názvy | 5/10 |
| 3 | Okno, průběh, výsledky, opakování. Potom posoudíš snímky. | 5/10 |
| 4 | Záloha, kontrola na Windows, samostatný souhlas se sloučením a vydáním | 3/10 |

## 6. Ověření

| Test | Rozsah |
| --- | --- |
| Automatické | Asi 25 testů bez internetu: vložení, nuly, skryté odkazy, spojení řádků, konflikt EPREL, pravidla Shoptetu, názvy při různé rychlosti, neúspěšný první odkaz, zrušení, nepodporované weby, záloha a obnova |
| Společné části | Stávající testy ImageDownloading, asi 4 nové pro stránku a PDF |
| Praxe na Windows | Jedna běžná tabulka a jeden produkt z každého z 21 obchodů, pokud je web dostupný |
| Vzhled | Světlý a tmavý motiv, 100 a 150 % |
| Regrese | Jednou před vydáním podle AGENTS.md |

Zátěžové testy a měření výkonu nejsou součástí.

**Hotovo, když**

- u podporovaných zdrojů najde stejné obrázky ve stejném pořadí jako FileDownload,
- opakované stažení stejné tabulky dá stejné názvy,
- u každého produktu je vidět výsledek, a když se nestáhl, důvod,
- žádný nepodporovaný odkaz se neztratí bez upozornění,
- seznam se po obnově ze zálohy vrátí celý.

## 7. Rozvržení okna

Dva návrhy k výběru, obrázky jsou v souborech projektu RadimHUB:

- **A:** seznam uprostřed, souhrn a hlavní tlačítko vpravo, jako ve Scribe.
- **B (doporučeno):** postup nahoře, seznam přes celou šířku, vlevo filtry s počty. Nepodporované weby tak mají vlastní filtr.
