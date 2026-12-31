# Harvester 0.1.0 – první samostatná verze

**Stav:** vydáno 31. 12. 2026, výsledky jsou v [§ 9](#9-vydání-010-31-12-2026). Téhož dne Radim rozhodl, že Harvester stahuje sám a FileDownload zůstane odděleným projektem, dokud se všechno nepřenese, a že přednost mají weby značek velké bílé. Rozsah, testy, okno B a programování v cloudovém vlákně **schválil Radim 31. 12. 2026**. Sloučení i vydání schválil také 31. 12. 2026.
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
| **16 značek velké bílé** | Celá galerie produktu: Bosch, Siemens, Samsung, LG, Whirlpool, Indesit, Gorenje, Hisense, Haier, Hoover, Liebherr, Amica, Mora, Lord, Teka a ETA |

Vybrané jsou značky, které FileDownload v základní cestě načítá obyčejným požadavkem, bez prohlížeče. Platí stejné země jako ve FileDownloadu, u Hisense bez italského webu, který prohlížeč potřebuje.

**Beko** se v bloku 1 vyzkouší také. FileDownload u něj má záložní cestu přes prohlížeč. Když web obyčejný požadavek přijme, bude Beko už v 0.1.0, jinak v 0.2.0.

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

> Od 31. 12. 2026 platí [návrh verzí 0.2.0 až 0.4.0](HARVESTER_0_2_0_PLAN.md), tabulka níže je původní.

| Verze | Obsah |
| --- | --- |
| **0.2.0** | Zbytek velké bílé: Electrolux a AEG, Miele, Kluge, případně Beko. Electrolux a AEG dnes FileDownload stahuje jen přes Chromium (asi 390 MB), proto se nejdřív ověří, jestli to jde bez něj. Otevření INPUT.xlsx. |
| **0.3.0** | 21 obchodů na Shoptetu, Shopify a další běžné platformy |
| **0.4.0 a další** | Ostatní značky a obchody po skupinách podle toho, které používáš nejčastěji |
| **Nakonec** | Cloudová úložiště, zdroje s prohlížečem nebo přihlášením. Chromium se přidá jen tehdy, když ho některá verze opravdu potřebuje. |

Ve FileDownloadu nejsou weby značek Candy, Philco, Concept, Zanussi, Guzzanti ani Romo. Pokud je potřebuješ, přidají se jako nové.

Až budou přenesené všechny weby, které používáš, FileDownload skončí. Nová doména se do té doby přidává do FileDownloadu. Jakmile je její platforma v Harvesteru, může se přidat rovnou tam.

Odložené nápady: historie běhů, opakování jen štítku nebo infolistu, ruční přiřazení sloupců, úprava buněk v seznamu, předávání výsledků do Prismu a Synapse.

## 4. Technické řešení

- Nový projekt `src/Modules/Harvester`, bez SQLite. Jedna nová knihovna: AngleSharp 1.11.4 pro čtení webových stránek (licence MIT, bez dalších závislostí).
- Obrázky stahuje, upravuje a ukládá stávající ImageDownloading a ImageProcessing. Názvy tvoří FileNaming.
- Pravidla webu jsou oddělená od okna, takže nový web na známé platformě znamená záznam v seznamu a test.
- Pravidla se přepisují podle chování FileDownloadu. Přihlašovací údaje ani jiný soukromý obsah se do veřejného repozitáře nepřenášejí.

**Změny ve společných částech**, schválením rozsahu se povolují jen tyto:

1. ImageDownloading: nová metoda pro stažení stránky a PDF se stejnou ochranou a limity jako u obrázků. Dnes umí jen obrázky. Stávající chování pro Synapse a Prism se nemění.
2. Shell: registrace modulu a jeho zálohy, odebrání neaktivní karty.

FileDownload se nemění.

## 5. Postup

| Blok | Obsah | Náročnost |
| --- | --- | --- |
| 1 | Zkouška EPREL, všech 16 značek a Beko skutečným připojením z Windows. Značka, jejíž web připojení odmítne, se přesune do 0.2.0. | 3/10 |
| 2 | Tabulka, kontrola, EPREL, přímé odkazy, pravidla značek, názvy | 6/10 |
| 3 | Okno, průběh, výsledky, opakování. Potom posoudíš snímky. | 5/10 |
| 4 | Záloha, kontrola na Windows, samostatný souhlas se sloučením a vydáním | 3/10 |

## 6. Ověření

| Test | Rozsah |
| --- | --- |
| Automatické | Asi 35 testů bez internetu: vložení, nuly, skryté odkazy, spojení řádků, konflikt EPREL, pravidla každé značky, názvy při různé rychlosti, neúspěšný první odkaz, zrušení, nepodporované weby, záloha a obnova |
| Společné části | Stávající testy ImageDownloading, asi 4 nové pro stránku a PDF |
| Praxe na Windows | Jedna běžná tabulka a dva produkty od každé značky |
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

## 8. Stav předání

Stav 31. 12. 2026, větev `claude/project-thread-v5diqh`. Bloky 1 až 3 a záloha jsou naprogramované. Obě zkoušky webů i kontrola na Windows proběhly a Radim schválil vzhled okna i kontroly webů. Větev je sloučená do `main` (PR 19, afc1b6b) a vydaná.

**První zkouška na Windows (7e88282):** pravidla našla 25 z 26 galerií, EPREL stáhl 3 ze 3 štítků i infolistů, zkontrolované obrázky patřily ke správným produktům. Testy 15 z 15 a ImageDownloading 8 z 8. Nedostatky a jejich opravy:

| Web | Co se stalo | Oprava |
| --- | --- | --- |
| Beko | Galerie nalezena, obrázky odmítnuté (HTTP 403) | Obrázky se žádají s veřejnými hlavičkami prohlížeče. Ověřeno druhou zkouškou, Beko zůstává v 0.1.0. |
| Liebherr | Dva originály nad 64 MB | Místo příliš velkého originálu se stáhne menší verze. Ověřeno, 12 z 12. |
| Teka | Jeden obrázek s více než 8 bity | Nepomohlo, menší verze má také 16 bitů. Radim 31. 12. 2026 schválil podporu 16bitových PNG ve společném ImageProcessing, výstup zůstává 8bitový. Ověřeno na Windows, 13 z 13. |
| Samsung | Jedna zkušební adresa už vede na seznam | I nová adresa vede na výpis. Harvester teď napíše, že produkt už na webu není. Adresa je ze zkoušky vyřazená. |

**Druhá zkouška na Windows (326f92f):** pravidla 25 z 26, celý postup 29 z 32 produktů, EPREL 3 ze 3. Nestáhl se Samsung (vyřazený produkt), jeden obrázek Teka a Miele (HTTP 403, plánované až na 0.2.0). Testy 28 z 28 a ImageDownloading 8 z 8. Automatická detekce našla u obou produktů Philco správné obrázky, ale skoro každý dvakrát, malý a velký. Proto se u detekce po stažení porovnají samotné obrázky, ze dvou velikostí stejného záběru zůstane větší a čísla souborů navazují. Různé záběry stejné velikosti se nikdy nespojí.

**Automatická detekce:** nově čte i obrázky zobrazené v galerii, každý jednou a v největší nabízené velikosti, bez souvisejících produktů. Na 10 uložených stránkách, kde předtím selhávala, našla celou galerii u 9; u Liebherru 10 z 12 obrázků. U LG vrátí navíc zmenšené náhledy a u některých webů menší velikost než pravidlo, proto pravidla značek zůstávají. Výsledek je v seznamu označený „nalezeno automaticky, zkontroluj“. Je zařazená v 0.1.0.

**Blok 2:** vložená tabulka z Excelu včetně skrytých odkazů, spojení řádků, různá čísla EPREL, kontrola, kopie řádků, stažení tří produktů najednou, názvy podle tabulky, důvody chyb, zrušení. Vše je v `src/Modules/Harvester/Harvester.Core`.

**Blok 3, okno:** modul `src/Modules/Harvester/Harvester.Module` podle rozvržení B. Kroky Vložit, Zkontrolovat a Stáhnout, seznam přes celou šířku, vlevo filtry s počty, dole vybraný produkt a volba čísla EPREL. Dále zrušení, zopakování nedokončených, otevření složky, kopie řádků pro INPUT.xlsx a vrácení vyprázdněného seznamu. Ovládá se i z klávesnice (Ctrl+V, Ctrl+C, Ctrl+A, Del). Seznam a výsledky přečkají restart, poškozený soubor se nepřepíše. Karta na Domů je aktivní.

**Kontrola podporovaných webů** (přání Radima 31. 12. 2026): v Nastavení, spouští se ručně. Ukázkový produkt každé značky projde stejným pravidlem jako při stahování a první obrázek se stáhne do dočasné složky, u EPREL štítek a infolist. Výsledek je „Funguje“, „Web se změnil“, „Nejde stáhnout“ nebo „Chybí ukázka“, problémy jsou nahoře. Po úspěšném stažení si modul u každé značky zapamatuje poslední produkt a příště začne jím, vestavěné ukázky jsou náhradní. Zapamatované produkty se nezálohují.

**Záloha:** Backup V2 ukládá seznam a nastavení, výsledky a stažené soubory ne. Obnova a zavření aplikace se odmítnou, dokud běží stahování.

**Společné části:** `DocumentDownloader` pro stránky, JSON a PDF a nové volitelné hlavičky obrázku. Přihlašovací hlavičky a cookies se odmítnou. Prism a Synapse hlavičky nepoužívají, jejich chování se nemění.

**Ověřeno:** `RadimHub.Harvester.Tests` 32 z 32, porovnání obrázků pod Wine. Okno, karta a záloha: `RadimHub.Tests -- --harvester` 10 z 10 pod Wine, i v nejmenším okně a při 150 %. Start aplikace, obnova a zámky (`--settings-composition`): 10 z 12 spuštěných pod Wine; RV-01 (Heritage) a SPB-09 (velikost úložiště) tam skončily na chybě souborového systému Wine. Porovnání pravidel s FileDownloadem: 1028 případů stejných, 3 neškodné rozdíly.

**16bitové PNG:** testy ImageProcessing, ImageDownloading a ImageBatch mají pod Wine stejné výsledky jako před změnou, nová kontrola 16bitového PNG prošla. Zápis souborů tam Wine neumí, proto je potřeba ImageDownloading a ImageBatch zopakovat na Windows.

**Kontrola na Windows (31. 12. 2026):** celé řešení sestavené v Release bez varování. Proběhla v izolovaném kandidátovi skutečnou myší a klávesnicí, ostrý profil zůstal beze změny.

| Oblast | Výsledek |
| --- | --- |
| Testy po opravách | Harvester.Tests 32 z 32, `--harvester` 10, `--settings-composition` 15, `--radimnexus` 51, vše bez chyby. |
| Testy před opravami | ImageProcessing 180, ImageDownloading `--checks-only` 8, ImageBatch 42, `--archivist-backup` 2, vše bez chyby. Opravy se jejich kódu netýkají, proto se neopakovaly. |
| Vložení z Excelu | Nuly na začátku kódu zůstaly, skrytý odkaz se přečetl, řádky se spojily, číslo EPREL šlo vybrat. |
| Stažení | Beko 5, Teka 13, Liebherr 12, Samsung 13 obrázků, Philco 12 a 11. Třikrát štítek i infolist. |
| Teka, 16bitový obrázek | Barvy odpovídají originálu z webu, průměrný rozdíl pod 1 z 255. |
| Philco | Každá fotografie jednou, v největší velikosti, hlavní první, čísla navazují. Proti druhé zkoušce nic nechybí. Dvakrát zůstal jen energetický štítek, viz omezení. |
| Kontrola webů | 16 z 16 „Funguje“ (EPREL a 15 pravidel značek). Po stažení jiného produktu Beko použila ten stažený. Zavření uprostřed nenechalo nic v dočasné složce. |
| Průběh | Zkusit znovu, zrušení, zavření aplikace při stahování, restart, Vyprázdnit a Vrátit seznam, filtry, změna výstupní složky v pořádku. |
| Záloha a obnova | Sloučení zachová místní produkty a doplní chybějící. Nahrazení vrátí seznam ze zálohy. |
| 16bitové PNG v Prismu | PNG i JPG jsou 8bitové. PNG přesně, JPG s rozdílem nejvýš 3 z 255. |
| Vzhled | 1280 × 860, nejmenší okno, skutečných 150 %, světlý, tmavý a vysoký kontrast v pořádku. |

**Opravy z této kontroly:**

- Po otevření modulu nefungovalo Ctrl+V, dokud se nekliklo na tlačítko.
- Když se odrolovaný seznam prodloužil, řádky zmizely. Zmizel i zbytečný vodorovný posuvník a čáry pod posledním řádkem.
- Řádky zkopírované do Excelu ztrácely nuly na začátku kódu.
- Po zapnutí vysokého kontrastu za běhu nebyly řádky seznamu vidět.
- Hlášení „0 z 1 produkt“ má správný tvar.

**Oprava při vydání, Synapse:** regrese ukázala, že nová nastavení stahování `UserAgent` a `AcceptLanguage` nemají určeno, jestli patří do zálohy Synapse. V `XmlBackupContract.cs` jsou teď uvedená jako nezálohovaná. Obsah záloh ani verze Synapse se nemění.

**Neověřeno:** přepnutí měřítka mezi více monitory, zkušební počítač má jeden.

**Známá omezení:** u Philca může zůstat energetický štítek dvakrát, malý a velký. Mají trochu jinou sazbu a liší se víc než některé skutečně odlišné fotografie jiných značek, volnější porovnání by proto mohlo smazat správnou fotku. Obrázek smí mít nejvýš 64 MB a 32 Mpx. V galerii některých značek jsou i energetické štítky a reklamní grafika.

**Zkouška na Windows** z kořene repozitáře, složka zkoušky musí být prázdná:

```
dotnet run --project tests/RadimHub.Harvester.Tests -c Release
dotnet run --project tests/RadimHub.Harvester.Tests -c Release -- --zkouska artifacts/harvester-zkouska-2
```

**Další krok:** verze 0.2.0 podle § 3, vyžaduje samostatný souhlas.

## 9. Vydání 0.1.0 (31. 12. 2026)

- Sloučení i vydání schválil Radim 31. 12. 2026. Vydává se Harvester 0.1.0, Shell 1.3.0 a `RadimHub.ImageProcessing` 0.5.0. Verze Synapse se opravou z § 8 nemění.
- Licence AngleSharp 1.11.4 (MIT) je u `Harvester.Core` v `ThirdPartyNotices/AngleSharp` a kopíruje se do sestavení.
- S novými verzemi se Release sestavil bez varování a prošly `--harvester` 10 z 10, Harvester.Tests 32 z 32, `--settings-modernization` 9 z 9 (changelogy a stránka O aplikaci), `--radimnexus` 51 z 51, ImageProcessing 180 z 180 a `--settings-xml-export` 12 z 12.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 31. 12. 2026 sestavením z `main` (b0e54f9), všech 573 souborů je podle SHA-256 shodných s publikovaným výstupem a licence AngleSharp je mezi nimi. Izolované sestavení stejného kódu se spustilo nad prázdnými daty, Harvester hlásí 0.1.0 a Shell 1.3.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- Kandidát v `artifacts/candidates/harvester` je smazaný, složky obou zkoušek webů zůstaly.

**Plná regrese** proběhla jednou na afc1b6b, Release, Windows při 100 %, 285 sad, šest najednou na skrytých plochách. Rozsah je stejný jako u [Scribe 0.2.0](SCRIBE_0_2_0_PLAN.md#10-vydání-020-30-12-2026), navíc sady Harvesteru. Našla **jedno nové selhání**: `--settings-xml-export` 11/1, neurčená nastavení stahování v záloze Synapse. Po opravě prošlo 12 z 12 i ostatní sady `--settings-xml-*`, kromě známého selhání v `--settings-xml-lifecycle`.

| Oblast | Výsledek |
| --- | --- |
| Harvester, Scribe, Mastermind, Cookbook, Singularity, zálohy a obnova, zpracování a stahování obrázků, výchozí sada a ostatní zde neuvedené | PASS napoprvé |
| `--plat-sb3`, `--rozcestnik-cards`, XmlFeeds `check`, `b1`, `e1`, `g1`, `g2`, `g32`, `update-recovery`, šest testů `--image-workspace`, dva testy `--archivist` | napoprvé selhaly nebo překročily čas při plně vytíženém disku, při samostatném opakování prošly |
| `--settings-xml-lifecycle`, „The notice is clipped“ při 200 % | náhodné selhání, které se objevilo už v regresi Scribe 0.2.0. Upozornění schová dokončené načtení dat dřív, než ho test změří. Opakování i verze před Harvesterem (8689de4) mají shodně 11/1. |
| `--memoir` | na skryté ploše selhává, na viditelné prošla 62 z 62 |

Zbylá selhání jsou stejná jako v regresi Scribe 0.2.0, tedy před Harvesterem (PASS/FAIL): `--ui` 92/5, `--shell-ui` 10/3, `--review-ui` 5/1, `--settings-imageconverter` 32/2, `--image-redesign` 17/1, `--image-batch-retry` 0/5, `--image-workspace` 23/5, `--image-batch-ui` 6 selhání, `--archivist` 13 selhání (3 bez výsledku do 200 s), `--prism-ice` 33/10, `--prism-icd` 26/2, `--xml-feed-explorer-f1` 4/1, `--module-layout-f11` 3/1, `--settings-xml-lifecycle` 11/1, `--plat-sd1` 6/1, `--fluent-tabs` 0/1, ImageBatch `--c4` 18/3, Kalendář UI 72/3, XmlFeeds `d42`.

**Nespuštěno:** výkonnostní testy a online test map v `--archivist`, `--mastermind-clipboard`, sady nad velkými daty, měření výkonu a sady nad vydaným sestavením.

**Neověřené:** přepnutí měřítka mezi více monitory.
