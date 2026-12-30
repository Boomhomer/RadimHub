# Harvester 0.1.0 – okno nad FileDownloadem

**Stav:** směr schválil Radim 31. 12. 2026 („Souhlasím s tvou verzí“). Rozsah, testy a rozvržení okna v tomto dokumentu **čekají na schválení**, nic se neprogramuje.
**Nahrazuje** pro první verze postup HV-02 až HV-11 z [původní roadmapy](HARVESTER_ROADMAP.md). Mění rozhodnutí HV-D02 (vše nativně, bez Pythonu) a HV-D09 (povinné Chromium v distribuci). Ostatní dokumenty zůstávají jako podklad.

**Proč:** FileDownload se mění zhruba třikrát týdně a z 232 galerií v katalogu jich jen 67 používá běžné platformy. Úplný přepis by přinesl použitelnou aplikaci až po deseti etapách a každý nový web by se mezitím přidával dvakrát.

## 1. Záměr

Vložíš tabulku z Excelu, Harvester ji zkontroluje, stáhne obrázky a dokumenty a u každého produktu ukáže výsledek. Stahuje FileDownload na pozadí, takže fungují všechny weby, které umí dnes. Nový web se dál přidává jen ve FileDownloadu.

Předpoklad: Harvester poběží na počítači, kde už je Python a složka FileDownloadu. Obvyklá velikost dávky není známá, počítá se s desítkami až stovkami řádků.

## 2. Rozsah

### Nutné

| Část | Co umí |
| --- | --- |
| **Vložení** | Ctrl+V z Excelu, nebo otevření INPUT.xlsx. Sloupce SORT_KOD, EPREL a libovolný počet URL. Nuly na začátku kódů zůstanou, u odkazu schovaného pod textem se použije skutečná adresa. Další vložení řádky přidá. |
| **Kontrola** | Neplatný odkaz, neplatné číslo EPREL, řádek bez odkazu i EPREL. Řádky se stejným SORT_KOD se spojí v pořadí tabulky. Dvě různá čísla EPREL u jednoho kódu: vybereš jedno, do té doby se stáhnou jen obrázky. |
| **Stažení** | Průběh po produktech a tlačítko Zrušit. Co se stáhlo před zrušením, zůstane. |
| **Výsledky** | Hotovo, Částečně nebo Chyba s důvodem. Chybějící hlavní obrázek je vždy vidět. Otevření složky. |
| **Opakování** | Tlačítko stáhne znovu všechny odkazy neúspěšných a částečných produktů do nové složky. Celý produkt proto, aby názvy obrázků odpovídaly původnímu pořadí. |
| **Uchování** | Seznam a poslední výsledky přežijí zavření. Seznam a nastavení jsou v Backup V2, stažené soubory ne. |
| **Nastavení** | Složka FileDownloadu, výstupní složka a tlačítko, které ověří, že Python i FileDownload fungují. |
| **Vzhled** | Schválená [grafika s bednou](HARVESTER_ARTWORK.md), světlý i tmavý motiv. |

Struktura složek, úprava obrázků a názvy dokumentů EPREL zůstávají jako ve FileDownloadu.

### Názvy obrázků

Pořadí určuje tabulka, ne rychlost stahování: první odkaz začíná `ID.jpg`, další obrázky pokračují `ID_1.jpg`, `ID_2.jpg`. Když se odkaz nepodaří stáhnout, jeho první místo zůstane volné a jiný obrázek ho nezabere.

### Odloženo, nápady se uchovávají

- **0.2.0:** historie běhů, opakování jen štítku nebo jen infolistu, ruční přiřazení sloupců, přehled podporovaných webů.
- **Později po částech do C#:** EPREL a přímé odkazy na obrázky, potom Shoptet a Shopify. Každá část samostatně, zbytek dál obslouží FileDownload.
- Předávání výsledků do Prismu a Synapse, úprava buněk přímo v seznamu.

## 3. Technické řešení

- Nový projekt `src/Modules/Harvester`. Bez nové knihovny, bez SQLite a bez vlastního stahování.
- Harvester spustí FileDownload jako skrytý proces, předá mu dávku v JSON a čte z něj průběh po řádcích JSON. INPUT.xlsx přečte také FileDownload, aby pravidla pro odkazy byla jen na jednom místě.
- **Zrušení:** FileDownload dostane pokyn přestat přijímat další práci. Když do 10 sekund neskončí, Harvester ukončí jeho proces i s prohlížečem, který spustil.
- **Domluva obou stran:** formát má číslo verze. Když nesouhlasí, Harvester napíše, co aktualizovat, a nic nespustí.
- Okna, která FileDownload otevírá sám (přihlášení k SharePointu, potvrzení velkého obrázku), zůstanou beze změny.
- Přihlašovací údaje a cookies zůstávají ve FileDownloadu. Harvester je nečte, nezobrazuje ani nezálohuje. Seznam odkazů je v záloze čitelný, protože zálohy nejsou šifrované.

**Změny ve FileDownloadu** (soukromý repozitář, vlastní větev a pull request):

1. Režim pro Harvester: vstup a průběh v JSON, bez automatického otevírání složky a logu.
2. Názvy obrázků podle pořadí v tabulce. Změna platí i pro spuštění přes `run_fetcher.bat`. Dnes může při stejném kódu na dvou řádcích rozhodnout rychlost stahování.

**Změny ve společných částech RadimHubu:** registrace modulu a jeho zálohy v Shellu, odebrání neaktivní karty. Schválením rozsahu se povolují jen tyto.

## 4. Postup

| Blok | Obsah | Náročnost |
| --- | --- | --- |
| 1 | FileDownload: režim pro Harvester a názvy obrázků, s testy | 3/10 |
| 2 | Modul: vložení, kontrola, stažení, výsledky. Potom posoudíš snímky okna. | 5/10 |
| 3 | Záloha, nastavení, kontrola na Windows, samostatný souhlas se sloučením a vydáním | 3/10 |

## 5. Ověření

| Test | Rozsah |
| --- | --- |
| FileDownload | Stávající sada a asi 8 nových testů: pořadí názvů při různé rychlosti, stejný kód na dvou řádcích, neúspěšný první odkaz, zrušení |
| Modul | Asi 15 testů: vložení z Excelu, nuly, skryté odkazy, spojení řádků, konflikt EPREL, výsledky, zrušení, chybějící Python, záloha a obnova |
| Praxe | Jedna tvoje běžná tabulka a jedna malá s chybami, na Windows |
| Vzhled | Světlý a tmavý motiv, 100 a 150 % |
| Regrese | Jednou před vydáním podle AGENTS.md |

Zátěžové testy a měření výkonu nejsou součástí.

**Hotovo, když**

- stejná tabulka dá v Harvesteru stejné soubory jako `run_fetcher.bat` z téže verze FileDownloadu,
- opakované stažení stejné tabulky dá stejné názvy,
- u každého produktu je vidět výsledek a u chyby důvod,
- zrušení nenechá běžet žádný proces,
- seznam se po obnově ze zálohy vrátí celý.

## 6. Rozvržení okna

Dva návrhy k výběru, obrázky jsou v souborech projektu RadimHUB:

- **A:** seznam uprostřed, souhrn a hlavní tlačítko vpravo, jako ve Scribe.
- **B (doporučeno):** postup nahoře, seznam přes celou šířku, vlevo filtry s počty. U delší tabulky se tak rychle najde, co opravit.
