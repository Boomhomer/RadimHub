# Harvester 0.2.0 až 0.4.0 – výrobci a platformy

**Stav:** verze 0.2.0 vydaná 31. 12. 2026 a sloučená do `main` (navazuje vydaná [0.2.1](HARVESTER_0_2_1_PLAN.md)). Verze 0.3.0 má [vlastní plán](HARVESTER_0_3_0_PLAN.md). Od 2. 1. 2027 je 0.4.0 [výběr fotek](HARVESTER_0_4_0_PLAN.md) a černá technika se posouvá na 0.5.0, níže je původní číslování.
**Navazuje** na vydanou [verzi 0.1.0](HARVESTER_0_1_0_PLAN.md) a nahrazuje její § 3.

## 1. Cíl

Zadání Radima z 31. 12. 2026: umět přední výrobce velké bílé, malých domácích spotřebičů a černé techniky (televize a podobně) a všechny rozšířené platformy e-shopů, jako je Shoptet.

Weby se nepřidávají po jednom naslepo. Harvester 0.1.0 už umí galerii najít sám, a to i na webu bez vlastního pravidla. Nejdřív se proto jednou vyzkouší všichni výrobci z § 3 a pravidlo se napíše jen tam, kde automatické hledání nestačí.

## 2. Platformy

Podíl mezi českými weby s nástrojem pro prodej podle [WMTips](https://www.wmtips.com/technologies/e-commerce/country/cz/) k 31. 12. 2026. [BuiltWith](https://trends.builtwith.com/shop/country/Czech-Republic) měří jinak a pořadí se liší, Shoptet je první v obou.

| Platforma | Podíl | Dnes v Harvesteru | Návrh |
| --- | --- | --- | --- |
| Shoptet | 30,3 % | hledá se automaticky | 0.2.0 ověřit |
| WooCommerce | 20 % | hledá se automaticky | 0.2.0 ověřit |
| Webnode | 8,4 % | jen obecné hledání | 0.2.0 přidat |
| PrestaShop | 7,7 % | hledá se automaticky | 0.2.0 ověřit |
| Eshop-rychle | 6 % | jen obecné hledání | 0.2.0 přidat |
| Upgates | 5,1 % | jen obecné hledání | 0.2.0 přidat |
| Shopify | 4 % | hledá se automaticky | 0.2.0 ověřit |
| Webareal | 2,1 % | jen obecné hledání | 0.2.0 přidat |
| OpenCart | 2 % | jen obecné hledání | 0.2.0 přidat |
| Magento | 0,9 % | hledá se automaticky | 0.2.0 ověřit |
| Wix, Shopware, FastCentrik a další | do 2,1 % | jen obecné hledání | později podle potřeby |

Pět platforem, které už Harvester pozná, má dohromady asi 63 %. S pěti přidanými to bude asi 86 %.

**Ověřená platforma** znamená, že u tří různých obchodů našla celou galerii ve správném pořadí. Výsledek z ní se pak počítá jako podporovaný a nemá poznámku „nalezeno automaticky, zkontroluj“. Platí pro každý obchod na platformě, ne jen pro vyjmenované domény. Poznámka zůstane, když se galerie našla jen obecným hledáním.

## 3. Výrobci

Výběr značek vychází z nabídky českých prodejců, z toho, co už umí FileDownload, a z odhadu. Přesné podíly na trhu volně dostupné nejsou. Seznam může Radim kdykoliv změnit.

| Skupina | Umí 0.1.0 | FileDownload umí, Harvester ne | Nové |
| --- | --- | --- | --- |
| **Velká bílá** (0.2.0) | Bosch, Siemens, Samsung, LG, Whirlpool, Indesit, Gorenje, Hisense, Haier, Hoover, Liebherr, Amica, Mora, Lord, Teka, ETA, Beko | Electrolux, AEG, Miele, Kluge | Candy, Philco*, Concept, Zanussi, Smeg, Elica, Guzzanti, Romo |
| **Malé spotřebiče** (0.3.0) | ETA, Bosch | Philips, Tefal, Rowenta, De'Longhi, Braun, Nutribullet, Shark a Ninja, Roborock, Bissell, Domo, SodaStream, Remoska | Sencor, Krups, Kenwood, KitchenAid, Dyson, iRobot, Kärcher, Sage, Russell Hobbs, Tesla |
| **Černá technika** (0.4.0) | Samsung, LG, Hisense (u televizí ověřit) | Sony, Panasonic, TCL, Philips, JBL, JVC, Xiaomi, Hyundai | Sharp, Thomson, Orava, Bose, Yamaha, Denon, Marantz |

\* Philco našlo automatické hledání při zkouškách verze 0.1.0 správně, ověření zbývá jen u dalších produktů.

Zjištěno z veřejných adres, bez otevření webů: české stránky Candy mají adresy ve tvaru, který používá Shopify, stejně tak Hyundai Electronics. Pravděpodobně je tedy najde už dnešní verze.

## 4. Verze

| Verze | Obsah | Náročnost |
| --- | --- | --- |
| **0.2.0** | Zkouška všech skupin najednou, platformy podle § 2, zbytek velké bílé. Z dalších skupin i značky, které zkouškou projdou bez úprav. | 5/10 |
| **0.3.0** | Pravidla pro zbylé malé spotřebiče | 4/10 |
| **0.4.0** | Pravidla pro zbylou černou techniku | 4/10 |
| **Později** | Otevření souboru INPUT.xlsx, prodejci a velkoobchody z FileDownloadu, cloudová úložiště, zdroje s přihlášením, další platformy | – |

Otevření INPUT.xlsx bylo původně v 0.2.0. Tabulka se dá vložit přes Ctrl+V, proto má přednost víc webů.

## 5. Rozsah 0.2.0

1. **Zkouška výrobců a platforem.** Seznam ukázkových produktů z § 2 a § 3, pro každou značku dva, pro každou platformu tři obchody. Spustí ji agent na Windows jedním příkazem, protože z cloudu se na tyto weby nedá připojit. Výsledkem je přehled „našlo se / neúplné / web odmítl“ a uložené stránky, které zůstanou jen v PC a v souborech projektu.
2. **Platformy:** nové čtení pro Webnode, Eshop-rychle, Upgates, Webareal a OpenCart, oprava dosavadních pěti podle výsledků zkoušky.
3. **Velká bílá:** vlastní pravidla jen pro značky, kde automatické hledání nenajde celou galerii.
4. **Okno:** název platformy nebo značky u výsledku, bez nových tlačítek.
5. **Kontrola podporovaných webů** v Nastavení se rozšíří o nové značky a o jeden ukázkový obchod pro každou platformu.

**Mimo rozsah:** Chromium a obcházení ochrany webů. Electrolux a AEG dnes FileDownload načítá přes prohlížeč. Když web běžný požadavek odmítne, Harvester to napíše a produkt zůstane pro FileDownload. O prohlížeči (asi 390 MB) se rozhodne samostatně, až zkouška ukáže, kolika značek se to týká.

**Společné části:** žádná změna se nečeká. Kdyby ji zkouška ukázala jako nutnou, vyžádá si souhlas. FileDownload se nemění a nic soukromého se z něj do veřejného repozitáře nepřenáší.

## 6. Postup 0.2.0

| Blok | Obsah | Kdo |
| --- | --- | --- |
| 1 | Seznam ukázek a příkaz zkoušky | cloud |
| 2 | Spuštění zkoušky, předání výsledku a stránek | agent na Windows |
| 3 | Platformy a pravidla podle výsledků | cloud |
| 4 | Druhá zkouška, kontrola okna, regrese | agent na Windows |
| 5 | Sloučení a vydání po samostatném souhlasu | agent na Windows |

## 7. Ověření 0.2.0

| Test | Rozsah |
| --- | --- |
| Automatické | Asi 20 nových testů bez internetu na vymyšlených stránkách: každá platforma, každé nové pravidlo, podobné produkty mimo galerii, označení ověřené platformy, odmítnutý web |
| Beze změny | Všech 32 testů Harvesteru a uložené stránky značek z 0.1.0 dají stejné obrázky jako dosud |
| Praxe na Windows | Zkouška z bloku 2 zopakovaná po úpravách, jedna běžná tabulka |
| Vzhled | Seznam a Nastavení, světlý a tmavý motiv, 100 a 150 % |
| Regrese | Jednou před vydáním podle AGENTS.md |

**Hotovo, když**

- každá platforma z § 2 označená „0.2.0“ najde celou galerii u tří obchodů, nebo je u ní napsané proč ne,
- každá značka velké bílé z § 3 buď funguje, nebo Harvester jasně napíše důvod,
- značky z 0.1.0 dávají stejné výsledky jako dosud,
- přehled ze zkoušky určí obsah 0.3.0 a 0.4.0.

## 8. Stav prací (31. 12. 2026)

**První zkouška:** galerie se našla u 58 ze 115 stránek, 37 webů odmítlo. **Druhá zkouška:** 68 ze 78, k tomu krátká zkouška 19 odmítnutých webů. Pravidla níže jsou ověřená na stránkách uložených při obou zkouškách.

| Část | Stav |
| --- | --- |
| Shoptet, WooCommerce, Upgates, PrestaShop | ověřené platformy, výsledek je bez poznámky |
| Eshop-rychle, Webareal | jeden společný systém, šest obchodů, ale jen dvě ukázky mají víc obrázků, proto poznámka zůstává |
| Magento | funguje u dvou obchodů, třetí ukázka chybí, poznámka zůstává |
| OpenCart | čtení základního vzhledu ověřené u jednoho obchodu, další má vlastní vzhled a čte ho obecné hledání |
| Webnode | nový i starší systém, ukázky mají jen po jednom obrázku, poznámka zůstává |
| Shopify | obchody odpovídají HTTP 429, i po delším klidu. Čtení je hotové, neověřené |
| Concept, Guzzanti, Kluge, Philco, Miele, Electrolux, AEG | podporované značky |
| Candy | pravidlo je stejné jako u Haieru, web ale odpovídá HTTP 429, zatím neověřené |
| Smeg | galerie se najde, obrázky brzdilo přesměrování s mezerou v adrese. Úpravu společného stahování Radim schválil 31. 12. 2026 a je hotová: obyčejná mezera za názvem serveru se bere jako `%20`, ostatní kontroly zůstaly. Na živém webu ověřeno, u obou ukázek 10 obrázků |
| Elica | web pouští jen skutečný prohlížeč (spouští v něm kontrolní skript), Harvester ji ve 0.2.0 neumí. Řeší [plán 0.2.1](HARVESTER_0_2_1_PLAN.md) |
| Zanussi | český web vede jen na stránku podpory, produkty na něm zkouška nenašla |
| Romo | nemá vlastní web s produkty |

**Kontrola na Windows (47f0658b, 31. 12. 2026):** galerie se našla u 76 z 85 stránek. Opakování `--settings-xml-qualification` prošlo, první selhání nejspíš způsobil vytížený disk. `--settings-xml-lifecycle` má jedno selhání, stejné je i na `main`. Nálezy a opravy:

- **Electrolux a AEG** v okně nestáhly obrázky, server neodpověděl včas. Ve zkoušce webů se první obrázek stáhl hned. Dotazy se lišily jen hlavičkou `Accept`, okno ji neposílalo. Teď ji posílá, na živém webu zbývá ověřit.
- `--harvester` skončil 9 z 10, protože test měl napevno 16 kontrolovaných webů místo 29. Teď se počet bere z Harvesteru.
- **Shopify** odpovídá HTTP 429 i po 90 sekundách klidu, u všech čtyř obchodů. Další dotazy nemají smysl, Candy a tyto obchody ve 0.2.0 nejspíš nepůjdou stáhnout.
- **KitchenAid a Thomson** neodpověděly ani prohlížeči, zkoušené adresy asi nejsou v provozu.

**Vlastní jméno programu.** Electrolux, AEG, Miele, Tefal a Sony odmítají dotaz, který se vydává za prohlížeč, ale odpoví programu, který se představí jako `RadimHub-Harvester`. U podporovaných značek se tak Harvester představí rovnou, u ostatních webů to zkusí jednou po odpovědi HTTP 403 nebo 406.

**Zlepšené obecné hledání** (náhled vedle odkazu na plný obrázek, velikosti ve složkách a v dotazu) opravilo také SodaStream, Teslu, JVC, Yamahu, Rowentu, Krups a Marantz.

**Pro 0.3.0 a 0.4.0:** Philips, iRobot, Xiaomi, Kärcher, Russell Hobbs, TCL, JBL a jedna Yamaha potřebují vlastní pravidla. Dyson, Shark a Ninja, KitchenAid a Thomson zatím nejdou načíst vůbec.

## 9. Vydání 0.2.0 (31. 12. 2026)

- Sloučení (PR #21, `20176b40`) i vydání schválil Radim 31. 12. 2026. Vydává se **Harvester 0.2.0**; Shell (`1.3.0`) a všechny ostatní moduly i knihovny zůstávají beze změny verze. `RadimHub.ImageDownloading` zatím číslo verze nemá, změna přesměrování s mezerou za názvem serveru (`%20`) je zapsána v [MODULE_VERSIONING](MODULE_VERSIONING.md).
- **Ověření Electroluxu a AEG na živém webu:** `RadimHub.Harvester.Tests` prošly 46 z 46; zkouška `--zkouska artifacts/harvester-electrolux tests/RadimHub.Harvester.Tests/electrolux.txt` dokončila všechny 3 produkty ve stavu `Done` se stažením všech 39 obrázků na disk za 4 s (Electrolux `ew7f4692qc` 15 obrázků, AEG `lwr96944bc` 9 obrázků, AEG `lwr73964bc` 15 obrázků).
- **Sestavení a ověření (Release, Windows, `082bf73`):** celé řešení `RadimHub.slnx` se sestavilo v Release bez varování (`0 upozornění`, `0 chyb`). Rozsah předvydávací regrese se řídil aktualizovaným `AGENTS.md` (`082bf73`, potvrzeno Radimem – dotčené sady místo plošné regrese, protože PR 21 mění jen Harvester a 5 řádků přesměrování v `RadimHub.ImageDownloading`):
  - `RadimHub.Harvester.Tests`: 46 z 46 PASS
  - `RadimHub.Tests -- --harvester`: 10 z 10 PASS
  - `RadimHub.ImageDownloading.Tests --checks-only`: 8 z 8 PASS
  - `RadimHub.ImageBatch.Tests`: 42 z 42 PASS
  - `RadimHub.Tests -- --settings-composition`: 15 z 15 PASS
  - `RadimHub.Tests -- --settings-modernization`: 9 z 9 PASS (changelogy a stránka O aplikaci, ověřeno i po úpravě dokumentace)
  - `RadimHub.Tests -- --radimnexus`: 51 z 51 PASS
  - `RadimHub.Tests -- --settings-xml-export`: 12 z 12 PASS
- **Sestavení k vydání:** `artifacts/current` nahrazeno 31. 12. 2026 sestavením z `main` (`64d114c`), všech 573 souborů je podle SHA-256 shodných s publikovaným výstupem (`RadimHub.Harvester` `0.2.0`, `RadimHub.Shell` `1.3.0`) a licence AngleSharp je mezi nimi. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a po otevření modulu hlásí `Aktivní modul Harvester, verze 0.2.0` (ostrý profil zůstal beze změny). Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- **Neověřeno / omezení:** plošná regrese nesouvisejících modulů nebyla spuštěna (podle `AGENTS.md` `082bf73` a potvrzení Radima); Shopify a Candy (HTTP 429) ani Elica (vyžaduje skutečný prohlížeč, řeší [plán 0.2.1](HARVESTER_0_2_1_PLAN.md)) nejsou ve 0.2.0 ověřené; přepnutí měřítka mezi více monitory zůstává neověřené jako v 0.1.0.
