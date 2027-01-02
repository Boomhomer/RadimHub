# Harvester 0.3.0 – malé domácí spotřebiče

**Stav:** návrh z 2. 1. 2027, čeká na schválení. Nic z něj není naprogramované.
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
