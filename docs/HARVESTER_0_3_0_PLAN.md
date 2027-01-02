# Harvester 0.3.0 – malé domácí spotřebiče

**Stav:** rozsah a testy Radim schválil 2. 1. 2027. **Vydáno 2. 1. 2027**, viz oddíl 9.
**Navazuje** na vydanou [verzi 0.2.1](HARVESTER_0_2_1_PLAN.md) a na rozdělení verzí v [plánu 0.2.0](HARVESTER_0_2_0_PLAN.md).

## 1. Cíl

Přední výrobci malých domácích spotřebičů se stáhnou celí, bez poznámky „nalezeno automaticky, zkontroluj“. K tomu oprava Elicy, u které se dnes stáhnou technické výkresy místo fotek.

## 2. Stav značek

Podle stránek uložených při kontrole 31. 12. 2026.

| Skupina | Značky | Co je potřeba |
| --- | --- | --- |
| **A. Galerie chybí nebo je neúplná** | Philips, Kärcher, Russell Hobbs, iRobot, Xiaomi (vysavače) | vlastní pravidlo |
| **B. Našly se samy** | Tefal, Rowenta, Krups, De'Longhi, Braun, Kenwood, Sencor, Sage, Tesla, SodaStream, Dyson, Shark a Ninja | zkontrolovat pořadí a cizí obrázky, pak zařadit mezi podporované |
| **C. Hotové přes platformu** | Domo, Bissell, Remoska | jen ukázka do kontroly webů |
| **D. Nejisté** | KitchenAid, Nutribullet, Roborock | viz níže |
| **Oprava** | Elica | fotky produktu místo výkresů |

- **Philips:** běžná stránka je prázdná a kreslí ji až skript. Musí se otevřít v prohlížeči, stahování tak bude pomalejší (asi 10 až 25 sekund na produkt).
- **Kärcher, Russell Hobbs, iRobot, Xiaomi:** na uložených stránkách obrázky jsou, dnes se z nich ale najde jeden nebo žádný.
- **Xiaomi:** web má u vysavačů hlavně velkou reklamní stránku. Jestli nabízí i běžnou galerii, ukáže až zkouška.
- **Roborock:** odmítá dotazy (HTTP 429) i po delším klidu, stejně jako Candy. Zkusí se jednou v prohlížeči. Když odmítne i ten, zůstane bez podpory.
- **KitchenAid:** zkoušená adresa neodpovídá, nejdřív se najde platný web. **Nutribullet** se zatím nezkoušel.

## 3. Rozsah

1. Pravidla pro skupinu A a oprava Elicy.
2. Kontrola skupiny B na uložených stránkách. Značka, která projde, ztratí poznámku ke kontrole a přibude do „Kontroly podporovaných webů“.
3. **Jediný obrázek jako podezření:** když běžné hledání na neznámém webu najde jen jeden obrázek, Harvester zkusí stránku ještě v prohlížeči a vezme úplnější galerii. Takové produkty se tím o několik sekund zpomalí.
4. Jedna zkouška skupiny D na Windows.

**Mimo rozsah:** černá technika (0.4.0), INPUT.xlsx, prodejci, přihlašování a obcházení ochrany webů. Vzhled okna ani uložená data se nemění.

**Společné části:** žádná změna se nečeká. Kdyby byla nutná, vyžádá si souhlas.

## 4. Postup

| Blok | Obsah | Kdo |
| --- | --- | --- |
| 1 | Pravidla a kontrola podle uložených stránek | cloud |
| 2 | Zkouška na živých webech, u každé značky dva produkty, a uložené stránky k opravám | agent na Windows |
| 3 | Opravy podle zkoušky | cloud |
| 4 | Kontrola, sloučení a vydání po samostatném souhlasu | agent na Windows |

Pro Philips a skupinu D potřebuje blok 2 i zkoušku s prohlížečem. Připraví se jako testovací příkaz, který se nevydává.

## 5. Ověření

| Kontrola | Obsah |
| --- | --- |
| Automatické | Asi 12 nových testů bez internetu na vymyšlených stránkách: každé nové pravidlo, podobné produkty a piktogramy mimo galerii, Elica bez výkresů, jediný obrázek a prohlížeč |
| Beze změny | Všech 49 testů Harvesteru, 7 testů prohlížeče a 10 testů okna |
| Praxe na Windows | Dva produkty od každé značky ze skupin A a B, jedna běžná tabulka |
| Regrese | Dotčené sady podle AGENTS.md |

**Hotovo, když** každá značka ze skupin A a B stáhne celou galerii správného produktu, nebo je u ní napsané proč ne, Elica vrací fotky a značky z 0.2.1 dávají stejné výsledky jako dosud.

## 6. Stav předání

**2. 1. 2027, blok 1 hotový v cloudu.** Testy bez internetu 61 z 61 (49 původních a 12 nových), sestavení pro Windows bez chyb a varování. Živé weby odsud nejdou zkusit.

- **Podle uložených stránek vyšly správně:** Elica (4 fotky bez výkresů), Kärcher, Russell Hobbs, Tefal, Rowenta, Krups, De'Longhi, Braun, Kenwood, Sencor, Sage, Tesla, SodaStream, Dyson, Shark a Ninja.
- **Philips:** prohlížeč není potřeba, obrázky jsou ve veřejných datech produktu. Stejně **Xiaomi**, jeho stránka je jen reklama. Obojí napsané podle chování FileDownloadu, naživo nevyzkoušené.
- **Nutribullet** má stejný systém jako De'Longhi, pravidlo je proto společné, naživo nevyzkoušené.
- **iRobot:** uložená je jen stránka příslušenství, pravidlo pro vysavače je odhad a upraví se podle zkoušky.
- **Kärcher** ukazuje jen jeden obrázek produktu, k němu se berou fotky vlastností.
- **Otevřené otázky pro zkoušku:** jestli Tefal bez dotazu vrátí větší originál, jestli Dyson vrátí šířku 2000, a jestli mají Rowenta a Krups větší verze než dnešní malé obrázky.

**Zkouška na Windows:** `RadimHub.Tests.exe --harvester-trial <prázdná složka> [seznam]`. Stáhne produkty ze seznamu `harvester-zkouska.txt` celým postupem modulu včetně prohlížeče a zabalí zprávu, náhledy a uložené stránky do `vysledek.zip`. Do repozitáře výsledek nepatří.

## 7. Zkouška na Windows a opravy

**2. 1. 2027, blok 2:** 32 ze 44 řádků hotových, testy 61 z 61, okno 10 z 10, prohlížeč 6 ze 7.

| Nález | Oprava |
| --- | --- |
| **Tefal ukládal fotky podobných výrobků.** Kontrola v oddílu 6 ho označila za správný chybně, posuzovala jen adresy obrázků. | Galerie se čte ze skriptu stránky (vzhled Hyvä systému Magento). Když tam není, nestáhne se nic. Stejně nově postupuje i automatické hledání. |
| Philips: video v galerii | videa se vynechají |
| iRobot: u vysavačů nic | hlavní obrázek a fotky vlastností, bez přehledu a telefonu s aplikací |
| Shark a Ninja: pět fotek dvakrát | stejné záběry se spojí do jednoho |
| SodaStream: hlavní obrázek má data za koncem JPEG | data navíc se přeskočí, společná část `RadimHub.ImageProcessing` 0.5.1, schválil Radim 2. 1. 2027 v 10:10 |
| Krups, Rowenta: malé obrázky | web větší nenabízí, „velká“ stránka odkazuje na tytéž soubory |
| Tefal 15, Krups 20: adresa neexistuje | jiné ukázky |
| Test prohlížeče s opakovaným načtením | příčina neznámá, kód ani test se od 0.2.1 nezměnily; prověří se na Windows |

**Bez podpory zůstává:** KitchenAid (web neodpovídá) a Roborock (běžný dotaz odmítá HTTP 429, po kterém Harvester prohlížeč záměrně nepoužívá).

Testy bez internetu po opravách 61 z 61, pod Wine i spojení stejných záběrů. ImageProcessing `--b1` pod Wine 24 z 26; dva testy zápisu TIFF tam selžou i bez úpravy. Nový test JPEG prošel včetně převodu.

**Druhá zkouška na Windows:** testy ImageProcessing a ImageDownloading, `--harvester`, `--harvester-browser` a živě jen opravené značky.

## 8. Druhá zkouška na Windows

**2. 1. 2027:** živě 12 z 13 řádků, Tefal stahuje jen hledaný výrobek. Harvester.Tests 61 z 61, ImageDownloading 8 z 8, okno 10 z 10, ImageProcessing 180 z 181. V okně prošly Tefal, SodaStream i Elica.

| Nález | Oprava |
| --- | --- |
| Test prohlížeče s opakovaným načtením selhal i na `main` | Doba klidu běžela už od začátku navigace a při pomalém startu vypršela. Měří se od prvního čtení stránky (commit 9122c19 z PC), potom 7 ze 7 dvakrát. |
| ImageProcessing: starší test odmítal dva spojené JPEGy | Podle schválené změny 0.5.1 se načte první obrázek. Test teď ověřuje, že výstup je stejný jako z prvního obrázku samotného. |
| Krups: „chybí hlavní obrázek“, HTTP 400 | Nešlo o fotku, ale o značku „nový produkt“ na začátku galerie. Vynechá se, všech 10 fotek se stáhlo už při zkoušce. |
| iRobot 205: snímek s piktogramy | vynechá se podle názvu souboru |
| iRobot 205 a 105: telefon na hlavní fotce | Zůstává, je součástí jediné hlavní fotky, kterou web u produktu má. |

Po opravách v cloudu: Harvester.Tests 61 z 61, ImageProcessing pod Wine 176 ze 181. Zbylých pět jsou zápisy souborů, které Wine neumí a na Windows prošly.

## 9. Vydání 0.3.0 (2. 1. 2027)

Sloučení (PR 24, `55e7ff41`) i vydání schválil Radim 2. 1. 2027. Vydává se **Harvester 0.3.0** a **ImageProcessing 0.5.1**, Shell zůstává 1.6.0.

**Testy na Windows nad `55e7ff41`** (Release celého řešení, 0 upozornění, 0 chyb):

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Harvester.Tests` | 61 z 61 |
| `RadimHub.ImageProcessing.Tests` | 181 z 181 |
| `RadimHub.ImageDownloading.Tests --checks-only` | 8 z 8 |
| `RadimHub.ImageBatch.Tests` | 42 z 42 |
| `RadimHub.Tests --harvester` | 10 z 10 |
| `RadimHub.Tests --harvester-browser` | 7 ze 7 |
| `RadimHub.Tests --settings-modernization` | 9 z 9 |

**Živé weby:** napoprvé neodpověděl ani jeden web včas (oba najednou, po 11 s). Po několika minutách povolené opakování prošlo a náhledy byly prohlédnuté:

- **Krups EA913HE0:** hotovo, 10 obrázků, první je fotka kávovaru.
- **iRobot Roomba 205:** hotovo, 4 obrázky bez piktogramů. Telefon na hlavní fotce zůstává.

**Sestavení k vydání:** `artifacts/current` nahrazeno 2. 1. 2027 sestavením z `main` (`a863f7f`), všech 322 souborů je podle SHA-256 shodných s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a hlásí `Aktivní modul Harvester, verze 0.3.0`. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.

**Neověřeno:** plná regrese podle AGENTS.md neproběhla. Moduly, které sdílejí ImageProcessing (Prism, Heritage, Synapse, Memoir, Cookbook a Scribe), nemají s JPEG s daty navíc vlastní zkoušku, kryjí je testy knihovny. Ostatní nové značky se po posledních opravách živě neopakovaly, platí výsledky obou zkoušek v oddílech 7 a 8. Bez podpory zůstává KitchenAid a Roborock.
