# Harvester

## 0.4.0 – 2027-01-02

- Výběr fotek před uložením: po načtení se vedle seznamu ukáže galerie produktu a uloží se jen vybrané fotky. Na začátku je vybrané všechno.
- Hlavní fotku jde změnit, názvy souborů se přečíslují bez mezer. Dvojklik otevře velký náhled, galerie se dá ovládat i klávesnicí.
- Hotové produkty jde prohlížet, zatímco se ostatní načítají. Rozdělaný výběr přečká zavření aplikace.
- „Zkusit znovu“ načte nepovedené produkty do stejného výběru.
- „Stáhnout bez výběru“ ukládá všechno rovnou jako dosud.

## 0.3.0 – 2027-01-02

- Nové značky malých spotřebičů: Braun, De'Longhi, Dyson, iRobot, Kärcher, Kenwood, Krups, Nutribullet, Philips, Rowenta, Russell Hobbs, Sage, Sencor, Shark a Ninja, SodaStream, Tefal, Tesla a Xiaomi. Jejich výsledek nemá poznámku ke kontrole.
- Elica stahuje fotky produktu, ne technické výkresy.
- Když se na neznámém webu najde jediný obrázek, Harvester zkusí stránku ještě ve svém prohlížeči a vezme úplnější galerii. Takový produkt trvá asi o 10 sekund déle.
- Automatické hledání u obchodů na Magentu nebere fotky podobných výrobků místo hledaného.
- JPEG s daty navíc za koncem obrázku se stáhne, dosud se odmítal.
- Kontrola podporovaných webů zahrnuje i nové značky.

## 0.2.1 – 2026-12-31

- Vlastní prohlížeč na pozadí (WebView2, součást Windows). Spustí se, jen když web odmítne běžný dotaz nebo když galerii na stránce kreslí až skript. Nově se tak stáhnou třeba Elica, Dyson nebo Shark a Ninja.
- Prohlížeč má prázdný profil, který se po stažení smaže. K datům Edge ani Chromu se nedostane.
- U výsledku je poznámka „přes prohlížeč“. Když ve Windows prohlížeč chybí, Harvester to napíše a ostatní weby stáhne dál.

## 0.2.0 – 2026-12-31

- Nové značky: AEG, Concept, Electrolux, Guzzanti, Kluge, Miele, Philco a Smeg.
- Platformy e-shopů Shoptet, WooCommerce, Upgates a PrestaShop se poznají samy a jejich výsledek už nemá poznámku ke kontrole. Nově se čtou i galerie na Webnode, Eshop-rychle, Webareal a OpenCart, tam poznámka zůstává.
- U výsledku je název značky nebo platformy, ze které obrázky jsou.
- Automatické hledání lépe pozná plnou velikost obrázku a vynechá nabídku podobných produktů.
- Když web odmítne běžný dotaz, Harvester to jednou zkusí pod vlastním jménem.
- Kontrola podporovaných webů zahrnuje i nové značky a platformy.
- Omezení: web Candy a některé obchody na Shopify dotazy Harvesteru odmítají (HTTP 429).

## 0.1.0 – 2026-12-31

První vydání (RH-078): stažení produktových podkladů podle tabulky z Excelu.

- Vložení tabulky přes Ctrl+V: SORT_KOD, EPREL a libovolný počet odkazů. Nuly na začátku kódů zůstanou a odkaz schovaný pod textem se přečte. Řádky se stejným kódem se spojí.
- Kontrola před stažením: neplatné odkazy, chybějící údaje, nepodporované weby a výběr ze dvou různých čísel EPREL.
- EPREL: energetický štítek jako JPG a český infolist v PDF.
- Celé galerie značek Amica, Beko, Bosch, ETA, Gorenje, Haier, Hisense, Hoover, Indesit, LG, Liebherr, Lord, Mora, Samsung, Siemens, Teka a Whirlpool. Dále přímé odkazy na obrázky a automatické hledání galerie na ostatních webech, označené ke kontrole.
- Obrázky JPG s delší stranou nejvýš 1000 px, oříznutým bílým okrajem a názvy podle pořadí v tabulce.
- Výsledek u každého produktu s důvodem chyby, zrušení, opakování nedokončených a kopie nepodporovaných řádků pro INPUT.xlsx.
- Kontrola podporovaných webů v Nastavení, spouští se ručně.
- Seznam a výsledky přečkají zavření aplikace. Seznam a nastavení jsou součástí Backup V2.
