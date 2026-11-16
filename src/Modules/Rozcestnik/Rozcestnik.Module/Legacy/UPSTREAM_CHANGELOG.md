# Changelog

V tomto souboru jsou zaznamenány významné změny aplikace Rozcestník.

## [1.8.0] – 2026-11-05

### Přidáno

* Třetí režim zobrazení Condensed s kompaktními řádky, malou ikonou, skupinou, kopírováním a menu položky. Cesta a metadata složek jsou dostupné v tooltipu.
* Každá skupina včetně „Vše“ si samostatně pamatuje režim zobrazení a počty sloupců pro dlaždice, seznam i Condensed.
* Samostatná volba 1–6 sloupců pro Condensed; výchozí je jeden sloupec.

### Změněno

* Nastavení uvádí skupinu, pro kterou se upravuje zobrazení a rozložení. Řazení zůstává společné.
* Datové schéma verze 4 automaticky převezme dosavadní zobrazení a počty sloupců pro všechny existující skupiny bez změny položek.

## [1.7.6] – 2026-11-05

### Přidáno

* Tlačítko pro kopírování přesné cesty nebo URL do schránky v dlaždicovém i seznamovém zobrazení.
* Krátké potvrzení kopírování fajfkou a tooltipem bez otevírání položky.
* Akce „Kopírovat cestu“ v menu položky a zkratka Ctrl+C pro vybranou položku; kopírování textu ve vyhledávání zůstává zachováno.

## [1.7.5] – 2026-11-04

### Opraveno

* BAT a CMD soubory se spouštějí s pracovní složkou nastavenou na jejich umístění. Relativní cesty ve skriptech tak správně najdou vstupní soubory i při spuštění z Rozcestníku.

## [1.7.4] – 2026-08-03

### Opraveno

* Hlavička tmavého postranního panelu nyní skutečně používá novou vícebarevnou ikonu aplikace namísto původního obecného symbolu.
* Transparentní PNG ikony je vloženo přímo v sestavení a při zobrazení v aplikaci zachovává kontrast proti tmavému pozadí.

## [1.7.3] – 2026-08-03

### Opraveno

* Filtrování, přepínání skupin a řazení už znovu nevytváří celé stromy ovládacích prvků; existující dlaždice a řádky se pouze skryjí, zobrazí a přeuspořádají.
* Staré ovládací prvky se při skutečné obnově dat korektně uvolní, takže opakované filtrování nezpomaluje další vykreslování ani znovu nespouští načítání metadat složek.

## [1.7.2] – 2026-08-03

### Opraveno

* Plynulejší vertikální posun dlaždic i seznamových řádků při větším počtu položek.
* Dokončená metadata složek se do uživatelského rozhraní promítají po omezených dávkách, aby při scrollování nevytěžovala UI vlákno jednotlivými aktualizacemi.

## [1.7.1] – 2026-08-01

### Opraveno

* Překrývání metadat složky a cesty v seznamovém zobrazení.
* Seznamový box má dostatečný samostatný prostor pro název, skupinu s metadaty a úplnou cestu i při škálování DPI.

## [1.7.0] – 2026-08-01

### Přidáno

* Rekurzivní metadata složek: počet podsložek, počet souborů a jejich celková velikost.
* Zobrazení metadat v dlaždicovém i seznamovém režimu s podrobnostmi v tooltipu.

### Změněno

* Výpočet obsahu složek probíhá na pozadí, je omezen na dva souběžné průchody a výsledky se krátkodobě ukládají do cache.
* Nepřístupné části složek se bezpečně přeskočí, symbolické odkazy se nerekurzivně neprocházejí a rozpracované výpočty se při ukončení aplikace zruší.

## [1.6.1] – 2026-08-01

### Přidáno

* Galerie 27 vektorových ikon pro vlastní skupiny.
* Popisky ikon při najetí myší a ovládání výběru pomocí kláves se šipkami.

### Změněno

* Rozbalovací seznam ikon ve správci skupin nahradila přehledná mřížka s jednoznačným hoverem a označením vybrané ikony.

## [1.6.0] – 2026-08-01

### Přidáno

* Vlastní skupiny s možností přidání, přejmenování a volby ikony.
* Změna pořadí skupin přímo ve správci skupin.
* Bezpečné přeřazení položek při odstranění používané skupiny.

### Změněno

* Navigace, formuláře pro položky, drag and drop i řazení nyní pracují s uživatelskými skupinami.
* Datové schéma `links.json` bylo zvýšeno na verzi 3; dosavadní skupiny a jejich přiřazení se automaticky převedou bez ztráty dat.

## [1.5.0] – 2026-08-01

### Přidáno

* Přidávání souborů a složek přetažením do libovolné části hlavního okna.
* Předvyplněný potvrzovací dialog pro jednu přetaženou položku.
* Hromadné potvrzení společné skupiny a barvy pro více přetažených položek.

### Změněno

* Neplatné, duplicitní a již uložené cesty se při přetažení bezpečně přeskočí.
* Hromadné přidání se ukládá jako jeden celek, takže při chybě nezůstanou data jen částečně změněná.
* Klidový stav, přejetí myší a klávesový výběr položky mají jednoznačně odlišený obrys, výplň a barevný akcent.
* Ikona složky má přirozenější širokou siluetu a jemnější perspektivu přední hrany.

## [1.4.0] – 2026-07-31

### Přidáno

* Globální klávesová zkratka `Ctrl+Alt+Mezerník` pro zobrazení aplikace a aktivaci hledání.
* Ikona v oznamovací oblasti s příkazy pro otevření a skutečné ukončení aplikace.
* Režim jediné instance; opětovné spuštění aktivuje už běžící Rozcestník místo vytvoření další ikony v oznamovací oblasti.
* Výběr výsledků hledání pomocí kláves se zvýrazněním aktivní položky.
* Otevření vybrané položky klávesou Enter.
* Zkratka `Ctrl+F` pro okamžitý přechod do hledání.

### Změněno

* Po zobrazení aplikace je hledání automaticky připravené pro psaní.
* Psaní při práci v hlavním okně automaticky přesměruje text do vyhledávacího pole.
* Klávesy se šipkami nahoru a dolů procházejí zobrazené položky; mimo vyhledávací pole lze použít také levou a pravou šipku.
* Klávesa Escape, minimalizace a zavírací tlačítko skryjí aplikaci do oznamovací oblasti, aby ji bylo možné rychle znovu vyvolat.
* Hlavní okno a oznamovací oblast používají vlastní ikonu odvozenou od značky aplikace.

### Opraveno

* Selhání registrace globální klávesové zkratky už nebrání spuštění aplikace a zobrazí srozumitelné upozornění.

## [1.3.0] – 2026-07-30

### Přidáno

* Jednoznačné rozlišení odkazů pomocí vektorových ikon souboru a složky.
* Ruční volba typu ikony při přidávání a úpravě položky.
* Výběr základní barvy z pevné palety osmi barev.
* Automatické odvození odstínů obrysu a výplně ikony ze základní barvy.
* Barevný levý akcent, jednotný neutrální border a velmi světlá výplň celého boxíku položky.
* Živý náhled typu ikony a zvolené barevné varianty v editačním dialogu.
* Automatické určení typu ikony při výběru souboru nebo složky.
* Okno Co je nového s přehledem významných změn aplikace.
* Otevření přehledu změn kliknutím na číslo verze v hlavním okně.
* Samostatné nastavení 1–6 sloupců pro dlaždicové i řádkové zobrazení.

### Změněno

* Hlavní okno, dialogy, navigace a kontextová menu používají sjednocený moderní vizuální styl.
* Ovládací prvky mají kompaktnější rozložení, konzistentní focus a hover stavy a vlastní vektorové UI ikony.
* Dlaždicové i řádkové zobrazení používá přehlednější typografii a štítky skupin.
* Karty položek mají jemný gradient, jednotný stín a barevný akcent namísto různě výrazných barevných obrysů.
* Ikona složky používá čistý obrys otevřené složky se světlou výplní; ikona souboru detailnější kresbu s jemným stínováním.
* Ikony již nejsou odvozovány od skupiny ani přípony souboru.
* Ikony souboru a složky se vykreslují přímo v aplikaci a nejsou závislé na dostupnosti konkrétního fontu.
* Odstíny ikony a boxíku se počítají z jednoho identifikátoru barvy a neukládají se samostatně.
* Soubor `CHANGELOG.md` je vložen přímo do sestavení a zůstává dostupný také v jediném publikovaném EXE.
* Datové schéma `links.json` bylo zvýšeno na verzi 2.
* Data ze schématu 1 se automaticky převádějí na nové schéma bez ztráty uložených položek.
* Počet sloupců se při menší šířce okna automaticky přizpůsobí a po zvětšení se vrátí k uloženému nastavení.

### Opraveno

* Překrývání nadpisu hlavního okna a počítadla položek při odlišném DPI nebo vykreslení písma.
* Pád aplikace při přepnutí zobrazení v okamžiku zavírání kontextového menu.

## [1.2.0] – 2026-07-30

### Přidáno

* Modální dialog pro přidávání a úpravu položek.
* Výběr cílového souboru nebo složky.
* Kontrola povinných údajů a česká validační hlášení.
* Trvalé ukládání položek a nastavení do souboru `links.json`.
* Bezpečné ukládání dat přes dočasný soubor.
* Zálohování poškozeného datového souboru.
* Úprava a odstranění položek z kontextového menu.
* Potvrzení před odstraněním položky.
* Řazení podle názvu vzestupně, sestupně a podle skupiny.
* Uložení posledního režimu zobrazení a způsobu řazení.
* Podpora otevírání souborů, složek, aplikací, systémových příkazů a webových adres.
* Tooltip s celou cestou u zkráceného textu.
* Informace při prázdném výsledku hledání nebo filtrování.

### Změněno

* Ukázkové položky se vytvářejí pouze při prvním spuštění.
* Hledání pracuje s názvem i celou cestou a nerozlišuje velikost písmen.
* Hledání, filtrování podle skupiny a řazení lze používat současně.
* Uživatelská data se ukládají do `%LocalAppData%\Rozcestnik\links.json`.
* Verze aplikace se načítá z metadat sestavení a není zapsaná natvrdo v uživatelském rozhraní.

### Opraveno

* Neplatná nebo neexistující cesta již nezpůsobí pád aplikace.
* Chyby při načítání, ukládání nebo otevírání položek se zobrazují srozumitelným českým hlášením.
* Stav hledání, skupiny a režimu zobrazení zůstává zachován po úpravě položky.

## [1.1.0] – 2026-07-30

### Přidáno

* Druhé zobrazení položek ve formě dlouhých řádků.
* Přepínač mezi dlaždicovým a řádkovým zobrazením.
* Řádkové zobrazení s ikonou, názvem, cestou, skupinou a kontextovým menu.

### Změněno

* Sjednocené rozměry, zarovnání a rozestupy prvků v horní části aplikace.
* Vyhlazené vykreslování zaoblených rohů.
* Upravené rozložení ovládacích prvků pro různé velikosti okna a škálování Windows.
