# Heritage 1.4.0 — Multi-page Documents

**Stav:** vydáno 25. 12. 2026 jako Heritage 1.4.0; závěrečný report níže  
**Projekt:** RadimHUB / Heritage (Archivist)  
**Realizační větev:** `feature/heritage-1.4`  
**Výchozí stav:** vydaná a ověřená Heritage 1.3.0 / Shell 0.15.1 (`main` @ `3ad0a23`, zahrnující WANTED tint, odebrání obrázku v editoru, vyčištění prázdných vazeb v Diagnostice a revizi R4 přes `ICatalogBackupBridge`).  
**Cíl:** rozšířit katalog historických pohlednic na katalog různých fyzických sbírkových předmětů bez zhoršení každodenní práce s pohlednicemi.

## 1. Princip produktu

- Jeden fyzický sbírkový předmět = jeden katalogový záznam, jedno neměnné ID, jedna sada společných metadat.
- Jeden předmět může mít libovolný rozumný počet uspořádaných stran, panelů a doplňkových skenů v mezích ověřených stávajícím úložištěm.
- Záznam může vzniknout ještě před naskenováním předmětu. Chybějící fyzická strana není totéž co nenaskenovaná strana nebo nedostupný soubor.
- Typ dokumentu určuje výchozí strukturu, viditelná pole a vhodný způsob prohlížení, nikoliv oddělené úložiště.
- Katalog má nadále stejnou rychlou galerii a jednoduchý režim líc/rub pro pohlednice.
- Předměty lze evidovat v katalogu, kolekcích i seznamu Hledám (WANTED).
- Obrázky jsou hlavní obsah: detail se musí chovat jako karta sbírkového předmětu, ne jako výpis databázových polí.

### Podporované typy

| Typ | Kód (návrh nových kódů) | Výchozí struktura | Prohlížení |
|---|---|---|---|
| Pohlednice | postcard | Líc, rub | Stávající rychlý náhled, líc/rub |
| Fotografie | photograph | Líc, volitelný rub | Stávající režim |
| Korespondenční lístek | correspondenceCard | Líc, rub | Stávající režim |
| Dopis | letter | Číslované strany + volitelná obálka / přílohy | Stránky |
| Faktura | invoice | Číslované strany | Stránky |
| Brožura | booklet | Přední obálka, stránky, případně vnitřní obálky, zadní obálka | Jedna / dvě stránky |
| Leporelo | accordionFold | Panely jedné či obou stran, případně samostatná obálka | Panel / rozvinutý pás |
| Kniha | book | Přední a zadní desky, stránky, volitelně předsádky | Jedna / dvě stránky |
| Vícestránkový dokument | multipageDocument | Uspořádané stránky a volitelné přílohy | Stránky |

Nové kódy jsou návrhové; při implementaci se schválí a zafixují v kontraktu. Zachovat stávající kódy a jejich význam. Nepřejmenovávat staré typy ani plošně nepřevádět jejich záznamy.

## 2. Výchozí technické zjištění

Kontrola dostupného kódu repozitáře Boomhomer/RadimHub ukázala:
- [RecordDraft.cs / RecordSchema](https://github.com/Boomhomer/RadimHub/blob/main/src/Modules/Archivist/Archivist.Data/RecordDraft.cs): existuje typově řízený formulář, `components[]` a `pages[]`, výchozí líc/rub, přídavné součásti a číslované strany dopisu/faktury.
- [LegacyContract.cs](https://github.com/Boomhomer/RadimHub/blob/main/src/Modules/Archivist/Archivist.Data/LegacyContract.cs): původní kontrakt obsahuje pět typů, identitu součásti a strany, pořadí a odkazy na obrazová data.
- [DATA_CONTRACT.md](https://github.com/Boomhomer/RadimHub/blob/main/migration/archivist/DATA_CONTRACT.md): legacy normalizace má specifická pravidla, která mohou přepisovat výchozí pořadí a vazbu na imageSlot.

Tato zjištění nejsou plným auditem větve 1.3.0. Před zahájením samostatně projít aktuální nativní čtení/zápis, legacy import, navigaci mezi stránkami, přiřazování souborů, R3 operace, export, diagnostiku, zálohy i případné další specializované typy. Legacy kontrakt pro import původní aplikace nesmí být bezdůvodně přepsán tak, aby deklaroval nové typy jako vlastnosti původního formátu.

## 3. HER-14-01 — Univerzální model vícestránkového předmětu

### Identita a struktura

Rozšířit existující hierarchii:

```text
Katalogový záznam
├── společná metadata a metadata konkrétního typu
├── součásti (components[])
│   ├── hlavní dokument
│   │   └── uspořádané strany (pages[])
│   ├── obálka / přebal (volitelné)
│   └── přílohy / doplňkové skeny (volitelné)
└── reference na titulní snímek
```

- Zachovat existující ID záznamu, ID součásti a ID strany. Po změně pořadí nesmí vzniknout nová identita stránky.
- Titulní reference, pending operace v editoru, náhledy i doménové mutace musí adresovat stranu výhradně stabilní dvojicí `(componentId, pageId)` (kterou již nese `MediaSlot.PartId`), nikoliv pozičním indexem `components/{i}/pages/{j}`, který se při přesunu nebo odebrání stran posouvá.
- Oddělit stabilní ID, uživatelský popisek a pořadí. Číslo vytištěné na stránce může být římské, alfanumerické nebo zcela chybět; neodvozovat z něj interní identitu.
- Rozlišovat roli (obálka, strana, panel, desky, detail, celkový scan...), fyzickou stranu (líc/rub nebo A/B, případně neurčeno) a pořadí.
- U leporela používat stabilní identitu fyzického panelu a jednoznačnou vazbu jeho líce a rubu. Strany lze ukládat jako dvě stránky se společnou identitou panelu; nevytvářet druhý nezávislý seznam obrázků.
- U celé rozložené strany leporela umožnit volitelný celkový sken jako samostatnou doplňkovou přílohu. Nemusí nahrazovat jednotlivé panely ani se započítávat jako další fyzický panel.
- Pro líc/rub u původních typů zachovat jejich dosavadní vazbu na obrazová pole. Nová vrstva má sjednotit přístup, ne duplikovat ukládání.
- Titulní snímek referencuje existující stranu stabilním ID. Po odstranění zvoleného snímku použít transparentní výchozí náhradu (přední obálka, první dostupná hlavní strana, případně placeholder).
- Strukturu i souborové vazby měnit prostřednictvím jedné autoritativní doménové služby. Žádné ad hoc kopírování JSON do UI.

### Evidence úplnosti

| Oblast | Stavy |
|---|---|
| Fyzická existence stránky/panelu | Přítomný / chybí / neznámý |
| Fyzický stav | Neurčeno / bez zaznamenané vady / poškozený |
| Digitalizace | Bez skenu / naskenováno (odvozeno z vazby) |
| Dostupnost média | Dostupný / nedostupný / neověřený / nejednoznačný (diagnostika) |

- Umožnit volitelnou poznámku ke konkrétní straně/panelu (např. utržený roh, chybějící strana 7).
- Volitelný údaj o očekávaném počtu stran či panelů; odlišit od skutečně evidovaného počtu.
- Neznámý počet je platný stav. Heritage nesmí tvrdit, že je exemplář kompletní, pouze proto, že má naskenované všechny dosud vložené stránky.
- Počet fyzických panelů počítat podle jejich identity; šest oboustranných panelů znamená šest panelů, nikoliv dvanáct.

### Kompatibilita a migrace

- Upřednostnit aditivní rozšíření existujícího formátu. Přesný způsob verzování vychází z auditu aktuálního formátu katalogu.
- Stávající katalogy otevírat bez automatické nevratné migrace a bez samovolného přepisování souborů. Při nutné migraci provést kontrolu a ověřenou zálohu, migraci bezpečně transakčně a opakovatelně.
- Testovat neznámá pole, zachování dat, staré záznamy s více stránkami, legacy import i neznámé typy.
- Zpětná kompatibilita nesmí být pouhým tvrzením o otevření katalogu: ověřit, že předchozí stabilní verze při uložení nesmaže nové stránky, pořadí, role či vazby. Pokud bezpečný round-trip nelze zajistit, před zveřejněním zavést rozpoznatelnou ochranu proti nebezpečnému otevření/zápisu starým klientem (podle možností již existujícího formátu); jinak nová data do produkce nepouštět. Vždy doložit postup bezpečného návratu na starší verzi z předmigrační zálohy.
- Neměnit ID stávajících záznamů, členství v kolekcích, štítky, WANTED ani ručně nastavené názvy.

**Akceptace:** Starý katalog se v nové verzi korektně načte, běžné editace nemění nesouvisející data, nové předměty projdou uložením/restartem beze ztrát a pořadí neovlivní obrazové vazby.

## 4. HER-14-02 — Typy a metadata

Rozšířit registr typů, lokalizaci a podmíněná pole editoru. Neklonovat celý formulář pro každý typ.

| Pole | Brožura | Leporelo | Kniha | Obecný dokument |
|---|---|---|---|---|
| Autor, vydavatel, místo vydání | volitelné | volitelné | volitelné | dle potřeby |
| Rok/období, místo, země, poznámka | ano | ano | ano | ano |
| Jazyk, edice, náklad (je-li znám) | volitelné | volitelné | volitelné | volitelné |
| Rozměry zavřeného předmětu | volitelné | volitelné | volitelné | volitelné |
| Rozměry v rozloženém stavu | — | volitelné | — | — |
| Očekávaný počet stran/panelů | strany | panely | strany | strany |
| Provedení / vazba / způsob skládání | volitelné | harmonika / jiné / neurčeno | volitelné | — |

- Stav exempláře a poznámky jsou použitelné i u původních typů; nevyžadovat doplňování nových polí.
- Nový typ je dostupný při vytvoření záznamu i v editaci. Změna typu existujícího záznamu s médii musí mít srozumitelný náhled změn a zachovat strany/soubory; pokud není možné bezpečné mapování, změnu zastavit.
- Automatický generátor názvu respektuje typ, místo a rok; zůstává na vyžádání, nepřepisuje ruční název bez potvrzení. Přejmenování souborů je samostatná funkce.
- Číselník míst/zemí zůstává jednotný.

**Akceptace:** každý nový typ lze vytvořit, upravit, najít a zobrazit; nepatřičná pole nejsou ve formuláři viditelná, data jiných typů se však ztrátově nemažou.

## 5. HER-14-03 — Editor obrazových příloh

### Rozhraní

Pro vícestránkové typy nabídnout pracovní plochu:
- kompaktní společné údaje předmětu;
- navigovatelný seznam nebo filmový pás se stránkami, jejich stavem, pořadím a náhledy — implementovaný jako **virtualizovaný owner-drawn ovládací prvek** (stejně jako `GalleryView`), aby ani 100–300 stran nevytvářelo stovky WinForms `Control`ů a nevyčerpávalo GDI/USER handly;
- velký náhled aktivní strany;
- kontextové akce přidat před/za, nahradit, přejmenovat popisek, změnit roli, označit chybějící fyzickou stranu, přesunout, zvolit jako titulní snímek a odebrat obrazovou vazbu (navazuje na tlačítko `Odebrat` z 1.3.0; odpojí vazbu bez smazání souboru na disku a nezaměňuje se za chybějící fyzickou stranu);
- u leporela možnost přidat panel s jednou nebo dvěma stranami;
- vícenásobný výběr, přesuny drag & drop i tlačítky/klávesnicí.

Pro běžnou pohlednici zůstává jednoduchý editor líce a rubu, včetně existujícího přetažení souboru do konkrétního slotu.

### Hromadný import a řazení

- Přetažení více obrázků z Průzkumníku nebo výběr více souborů v dialogu přidá snímky do jednoho editovaného záznamu.
- Před potvrzením zobrazit náhled navrženého pořadí, cílových stran a duplicit. Výchozí přirozené řazení názvů (2 před 10), ručně upravitelné; nespoléhat na pořadí dodané Průzkumníkem.
- U oboustranného leporela umožnit zvolit sérii A, sérii B nebo střídavé přiřazení a vždy zobrazit mapování konkrétních panelů. Nepředpokládat automaticky směr rubu.
- Přetahování na konkrétní slot znamená připojit/nahradit podle jeho stavu; přetahování na seznam znamená přidat; stávající přetažení na samotnou katalogovou galerii zůstává jasně označeno jako tvorba nových záznamů.
- Archivovat až po potvrzeném uložení, v souladu se stávajícím bezpečným tokem médií. Zrušení editoru nesmí měnit katalog ani originály či zanechávat nové trvalé soubory.
- Při selhání importu/uložení vrátit katalog i nové spravované kopie do konzistentního stavu; existující originály se nepřepisují ani nemažou.
- Odebrání vazby nebo strany není automatické fyzické smazání souboru. Destruktivní akce neprovádět implicitně.

**Akceptace:** jedno šestipanelové leporelo lze vytvořit z dvanácti snímků najednou; po ručním přesunu, nahrazení, vložení a restartu souhlasí pořadí, objektové identity a otisky původních souborů. Ověřit i zrušení, konflikty a neplatné soubory.

## 6. HER-14-04 — Detail a specializované prohlížeče

### Společný vizuální princip

- Kompaktní hlavička s názvem, ID, typem a důležitými štítky; v centru samotný předmět.
- V širokém okně obrazová pracovní plocha a přiměřeně široký panel stručných metadat, v úzkém okně skládání pod sebe.
- Velké snímky bez zbytečně vysokých prázdných bloků. Zachovat poměr stran, neřezat původní obraz.
- Žádné interní klíče, technické příznaky ani opakované údaje v běžném detailu. Diagnostiku zobrazovat samostatnou akcí.
- Použít stávající vizuální jazyk Heritage a navázat na případný redesign detailu dokončený před 1.4.0.
- Jednoznačné scrollování a dostupné ovládání také v malém okně; bez překryvu nebo oříznutého konce.
- Zachovat klikací zóny karet zavedené v 1.2.1: jednoklik na oblast obrázku okamžitě otevře zvětšený náhled titulního snímku, jednoklik do prostoru pod obrázkem vybere kartu a dvojklik otevře detail. Zachovat výběr karet a `Esc`.

### Režimy

1. **Líc/rub** – nezměněný rychlý režim pohlednic a fotografií.
2. **Jedna stránka** – předchozí/další, aktuální pozice, náhledový pás, klávesy šipek, zoom/pan, přizpůsobení oknu.
3. **Dvoustrana** – podle pořadí fyzického dokumentu, samostatná přední/zadní obálka, volitelná úvodní levá/pravá pozice. Chybějící strana má jasný placeholder; nepárovat přes ni nesprávné strany.
4. **Leporelo** – přepínač panel / rozvinutý pás (virtualizovaný owner-drawn pás bez vytváření stovek dětských ovládacích prvků); přepínání stran A/B, vodorovný posuv, zoom, přechod na konkrétní panel. Pořadí rubu odpovídá zvolené fyzické orientaci (explicitně uložená volba nebo přehledné mapování), nikoli otočení či zrcadlení skenu. Zachovat mezery mezi panely a skutečný poměr stran. Volitelný celkový sken zobrazit vedle režimu virtuálního pásu, pokud existuje.
5. **Přílohy** – přístup k obálce, podacím lístkům a detailním skenům bez narušení hlavní sekvence.

Virtuální pás skládá dostupné snímky pro prohlížení; není to automatické sešívání obrazových dat. Chybějící panel zůstane viditelný na správném místě. Nevyrábět nový originál ani neodhadovat chybějící obsah.

### Kvalita vizuálu

Na začátku připravit kompaktní grafické návrhy detailu leporela (panel, rozvinutý pás), brožury a editoru, včetně realisticky zaplněného záznamu. Návrhy jsou součástí implementační etapy, nikoliv její konečný výstup. Porovnání před/po musí používat skutečně spuštěný izolovaný kandidát. Nestačí zkontrolovat existenci ovládacích prvků nebo pouze syntetické minimální záznamy.

**Akceptace:** uživatel na reálném rozměru okna snadno pozná typ a předmět, většinu obrazové plochy zabírají snímky, procházení funguje i při chybějících stranách a bez načítání všech plných skenů do paměti.

## 7. HER-14-05 — Galerie, kolekce, hledání, statistiky

- Jeden předmět = jedna karta. Titulní snímek odpovídá zvolené obálce/panelu.
- Vedle stávajících štítků stručný údaj pouze u relevantních typů: např. „12 stran“ nebo „6 panelů“. Nezahlcovat kartu podrobnými počty skenů. ID zůstává, ruční název se zobrazuje jen dle současných pravidel.
- Stejná karta v katalogu, kolekcích a Hledám; zachovat jemný červený WANTED tint vydaný v 1.3.0.
- Filtr podle typu včetně nových typů; hledání ve společných i relevantních typových metadatech. Vyhledávání celého textu uvnitř snímků není součástí této verze.
- Přidat nebo upravit statistiky podle typu; počty fyzických předmětů, evidovaných stran/panelů a připojených snímků držet odděleně.
- Zachovat stávající kolekce, štítky, filtry místa a země, dávkové změny a původní statistiky bez změny významu.
- Tisk/export katalogové karty musí znát nové typy a titulní snímek; automatické sazby celé knihy nebo brožury jsou mimo rozsah.
- Prověřit výběr titulního snímku kolekce z vícestránkového záznamu.

**Akceptace:** například jedna brožura s deseti skeny a jedno oboustranné leporelo se šesti panely jsou dva předměty v galerii a statistikách, nikoliv 22 předmětů. Vše funguje i bez skenů.

## 8. HER-14-06 — Média, názvy, diagnostika a zálohy

### Identita a názvy

- Názvy se odvozují od ID záznamu (`Pxxxxxx`), součásti a stabilní identity strany/panelu podle již schválené konvence R3 (`{ID}_front.{ext}`, `{ID}_back.{ext}`, `{ID}_{componentId}_{pageId}.{ext}`); lidské pořadí (`pageOrder`) je samostatné pole a není součástí názvu souboru.
- Ilustrační příklady v platné konvenci R3 (bez zavádění druhého vzoru `HER-`):
```text
P000428_main_cover.jpg
P000428_main_page-1.jpg
P000428_main_panel-1-a.jpg
P000428_main_panel-1-b.jpg
P000428_overview-1_front.jpg
```
- Číslo ve stabilním názvu nesmí vyžadovat přejmenování všech souborů při každé změně pořadí. Pokud by současná konvence takové číslo chápala jako pořadí, použít stabilní identifikátor; popisky v UI jsou nezávislé.
- Zachovat stávající pravidla pro pohlednice, součásti a strany, včetně existujícího nástroje Sjednotit názvy obrázků. Při výběru záznamů přednostně nabídnout vybrané.
- Nástroj musí zkontrolovat kolize, nepřepsat existující nesouvisející soubory, mít náhled a potvrzení, zachovat přípony a používat stávající transakční/žurnálovaný mechanismus R3.

### Diagnostika

- Všechny obrazové sloty nových typů zahrnout do inventury, diagnostiky, ručního spárování a bezpečného hromadného dohledání přesunutých obrázků.
- Jednoznačně rozlišit záměrně nedigitalizovanou nebo fyzicky chybějící stránku od nefunkční cesty k připojenému souboru i od rozbité/prázdné vazby po importu. Akce `Vyčistit prázdné vazby` z 1.3.0 nesmí nikdy mazat záměrně evidované nenaskenované nebo fyzicky chybějící strany vícestránkového dokumentu.
- Automatické přiřazení pouze pro jednoznačný, úplný a aktuální výsledek; při chybě inventury, více kandidátech nebo změně souboru nic neopravovat automaticky.
- Při sdíleném souboru mezi záznamy či stranami respektovat všechny reference; nevytvářet nebezpečné implicitní kopie a mazání.
- Zachovat existující média mimo katalogovou strukturu podle stávajících pravidel inventury a záloh.

### Zálohy a obnova

- Navázat na skutečně vydaný mechanismus 1.3.0: Shell spravuje katalogové zálohy, Heritage spravuje obrazová data v rozsahu schváleného návrhu a ověřeného formátu.
- Zálohovat všechny nové součásti a obrazové sloty, nejen první obrázek/titulní snímek. Zajistit obnovu pořadí, oboustranných panelů, úplnosti a titulní reference.
- Neměnit svévolně formát Backup V2 ani bezpečnostní vazby mezi katalogovou a mediální zálohou.
- Zajistit stejnou konzistenci při souběhu importu, přejmenování, zálohování a obnovy. Obnovu vyzkoušet v druhém izolovaném profilu.
- Před/po porovnat SHA-256 originálů a kontrolovat úplnost referencí. Náhledy jsou odvoditelná cache, ne náhrada originálů.

**Akceptace:** obnovený vícestránkový předmět zobrazuje správné strany, všechny dostupné originály mají stejné otisky a chybějící stránky zůstávají správně označené.

## 9. Výkon, bezpečnost a ověření UX

- Lazy loading náhledů, virtualizovaný owner-drawn filmový pás a rozvinutý pás leporela (dekódování a držení jen viditelných náhledů + malého okolí), dekódování plného snímku pouze podle potřeby, omezená cache a korektní uvolnění obrazových prostředků při navigaci a zavření.
- Velké dokumenty nesmí blokovat celý UI thread. Při načítání zobrazit nevtíravý stav, umožnit přerušení a zahodit výsledky pro již neaktivní stránku.
- Soubory s neplatným formátem, nepřístupnou cestou či extrémní velikostí bezpečně odmítnout nebo zobrazit srozumitelnou chybu. Nepřepisovat originály, nepřijímat traversal mimo schválený kořen.
- Změřit baseline před implementací a stejný scénář po ní: katalog s 3 000 a 10 000 záznamy, mix typů, pohlednice a dokument se 100–300 snímky, první a opakované otevření editoru/prohlížeče. Zapsat prostředí, velikosti snímků a jednotlivé výsledky.
- Zachovat cíle 1.2.0 pro otevření editoru běžné pohlednice na 3 000 záznamech (první otevření do 500 ms, opakované do 200 ms, pokud jsou podmínky srovnatelné). U vícestránkových režimů stanovit měřitelný rozpočet v checkpointu A po měření; oddělit zobrazení UI a dostupnost plného snímku.
- Ověřit světlý/tmavý motiv, 100/125/150/200 % DPI, minimální, běžné (1280×800) a maximalizované okno, dlouhé názvy, horizontální i vertikální originály, klávesnici a skutečné drag & drop z Průzkumníku. Minimum okna vychází ze stávajícího Shellu.
- Na velkém displeji zkontrolovat skutečné využití plochy, nejen absence technických překryvů. Ruční vizuální kontrola je samostatná schvalovací podmínka.

### Zkušební exempláře

| Fixture | Obsah a hraniční stav |
|---|---|
| Stará běžná pohlednice | Líc/rub, pouze líc, bez média, WANTED |
| Starý dopis/faktura | Více stran, obálka/příloha, zachování starých vazeb |
| Brožura | Obálky, 8 stran, rozložené dvojstrany, chybějící strana |
| Leporelo | 6 panelů × 2 strany, obrácený směr rubu, různé poměry stran |
| Neúplné leporelo | Chybějící panel, nenaskenovaný rub, nedostupný soubor, celkový scan |
| Kniha | 100–300 snímků, nečíslované stránky, dlouhý název, různé velikosti souborů |
| Obecný dokument | Neznámý očekávaný počet, ruční pořadí, bez obálky |
| Poruchové scénáře | Duplicita, kolize, zrušení, selhání I/O, zamčený soubor, souběh, obnova |

Použít syntetická nebo výslovně poskytnutá testovací data, přednostně kopii uživatelova leporela pro praktickou akceptaci. Nikdy automaticky nesahat do jeho ostré sbírky.

## 10. Implementační checkpointy

| Blok | Rozsah | Výstup / rozhodovací brána |
|---|---|---|
| A — kontrakt a základ | HER-14-01 + HER-14-02, audit závislostí, baseline, grafické mockupy | Schéma, datové testy, prokázaná kompatibilita, potvrzené UX řešení |
| B — pracovní tok | HER-14-03 + HER-14-04 | Funkční editor, specializované prohlížeče, ukázkové předměty, předběžná UX a výkonová kontrola |
| C — integrace | HER-14-05 + HER-14-06 | Galerie, statistiky, média, přejmenování, diagnostika, backup/restore a regresní testy |
| D — kvalifikace | Kompletní kandidát | Release build, testovací protokol, skutečné screenshoty, nezávislé review a praktické vyzkoušení |
| E — vydání | Až po explicitním schválení | Aktualizace verzí, changelog, merge do main, produkční build podle AGENTS.md |

Checkpointy jsou části jedné implementační etapy, ne pouze samostatné návrhy. Vzhledem k rozsahu etapy jsou doporučeny dvě krátké rozhodovací zastávky před plynulým pokračováním:
- **Po Bloku A:** schválit přesný JSON kontrakt, adresaci `(componentId, pageId)`, stabilní R3 názvy a doloženou zpětnou kompatibilitu se 1.3.0.
- **Po Bloku B:** vizuálně zkontrolovat reálný editor a prohlížeč leporela + brožury před napojením statistik, R3 a záloh v Bloku C.

Při neshodě návrhu či hrozbě ztráty dat zastavit dotčenou práci; neobcházet bránu.

### Pravidla práce v repozitáři

1. Přečíst aktuální AGENTS.md, ověřit stav Git, worktrees, výchozí commit a případnou práci dalších nástrojů.
2. Pro etapu použít stávající pracovní kořen a schválenou pracovní větev; nový worktree či klon pouze s výslovným souhlasem uživatele. Nevyměňovat sdílený checkout pod jiným agentem.
3. Každý dokončený checkpoint doložit buildem a cílenými testy, aktualizací tohoto plánu, samostatným commitem a ověřeným pushem.
4. Na konci spustit datové/UI testy a regresi Backup V2 v rozsahu výslovně schváleném uživatelem podle AGENTS.md, zaznamenat přesné příkazy, výsledky a čas. Případná dřívější selhání ověřit na skutečném baseline, ne pouze přejmenovat na známý stav.
5. Kandidát v izolovaném profilu (např. `artifacts/her14/kandidat/run-candidate.cmd`); ověřit identitu buildu, SHA-256, čistý start, restart, uložení a obnovu. Žádný zápis do ostrého profilu včetně nastavení Shellu.
6. Autorské ověření není nezávislé review. Evidovat PASS / FAIL / NOT RUN a důvod, neoznačovat neprovedené testy jako úspěšné.
7. Bez souhlasu neměnit main, produkční `artifacts/current`, ostrá data ani nevydávat verzi. Konkrétní čísla sdílených knihoven určit až dle zasažených kontraktů a repozitářových pravidel.

## 11. Definice hotového vydání

- [ ] Všechny nové typy lze vytvořit a procházet.
- [ ] Leporelo podporuje skutečné fyzické panely, obě strany, orientaci, rozvinutý pás a chybějící panely.
- [ ] Brožura a kniha fungují v jedno-/dvoustránkovém režimu.
- [ ] Model zachovává identitu a pořadí při editaci, rušení, restartu a obnově.
- [ ] Galerie zobrazuje jedinou kartu předmětu; počty objektů, panelů, stran a médií jsou správné.
- [ ] Stávající pohlednice a ostatní typy nevyžadují převod, přeučení workflow ani nové povinné údaje.
- [ ] Přejmenování, R3 operace, relink, diagnostika, zálohy a obnova pokrývají všechny relevantní sloty.
- [ ] Kompatibilita starších verzí nebo bezpečná blokace nekompatibilního zápisu je doložena.
- [ ] Testy integrity, chybových stavů, výkonu a vizuálu mají doložené výsledky.
- [ ] Kandidát je prokazatelně izolovaný a odpovídá kvalifikovanému kódu.
- [ ] Nezávislé review nemá nevyřešené blokující nálezy; praktická kontrola uživatelem zahrnuje reálné leporelo a běžnou pohlednici.
- [ ] Produkční vydání schváleno uživatelem.

## 12. Mimo rozsah 1.4.0

Aby se etapa nerozrostla mimo schválený cíl, odložit:
- OCR, automatický přepis textu, AI klasifikaci nebo překlad;
- automatické sešívání a perspektivní korekce skenů;
- import/export celých vícestránkových PDF/DjVu a automatický rozklad těchto souborů (1.4.0 pracuje s obrazovými přílohami v aktuálně podporovaných formátech);
- automatické generování kompletních elektronických brožur, 3D animace rozevírání knih a simulaci fyziky papíru;
- redesign celého Shellu, nový samostatný databázový systém, nový obecný správce souborů, nové zálohovací formáty bez prokázané potřeby.

## 13. Návrhová rozhodnutí k potvrzení

1. Jednotný model součástí a stran, nikoliv samostatná tabulka nebo úložiště pro každý typ.
2. Kniha je součástí 1.4.0 se stejnou základní funkcionalitou jako brožura; velké dokumenty jsou součástí výkonové kvalifikace.
3. Fyzická úplnost, poškození a dostupnost skenu se evidují odděleně.
4. Řazení je nezávislé na identitě strany a stabilním názvu souboru.
5. Přesné nové kódy typů, datová reprezentace panelu, formát verzování a názvy se zafixují v checkpointu A po ověření 1.3.0.
6. Cílem je plná implementace až po izolovaného kandidáta; žádné automatické vydání.

## Stav předání

Historický stav před vydáním: implementace bloků A–D na větvi `feature/heritage-1.4` (tehdejší worktree `D:\Projects\RadimHub-HER14`) byla dokončena a autorsky kvalifikována před merge, navýšením verzí a publikací do `artifacts/current`:

- **Blok A (`HER-14-01` + `HER-14-02`):** univerzální datový model (`DocumentStructure.cs`, `CatalogDocumentStructureChanges.cs`), stabilní adresace `(componentId, pageId)` (`PageRef`), 4 nové typy (`booklet`, `accordionFold`, `book`, `multipageDocument`) s metadaty a českou lokalizací (`RecordDraft.cs`, `CatalogText.cs`), 1.3.0 zpětná kompatibilita (`imageFrontRelativePath` cover sync + mirror guard v `Media.cs`).
- **Blok B (`HER-14-03` + `HER-14-04`):** virtualizovaný owner-drawn filmový pás (`PageFilmstripView.cs`, 0 dětských WinForms `Control`ů), editor stran a panelů (`MultiPageEditorDialog.cs`, přirozené hromadné řazení, panely A+B, stavy existence/poškození/poznámka, titulní snímek, nedestruktivní odebrání) a specializovaný prohlížeč (`MultiPageViewerDialog.cs`: Jedna stránka, Dvoustrana, Leporelo – rozvinutý pás A/B s orientací rubu, Přílohy).
- **Blok C (`HER-14-05` + `HER-14-06`):** zkrácený badge počtu stran/panelů na kartě v galerii (`GalleryView.cs`), oddělené počty fyzických předmětů / stran / panelů / skenů ve statistikách (`CatalogStats.cs`), hledání v nových metadatech (`CatalogSearch.cs`), nulové falešné hlášení záměrně nenaskenovaných/chybějících stran v Diagnostice.
- **Blok D (Kvalifikace a kandidát):** Release `win-x64` build 0 varování / 0 chyb; `HER-14` **PASS**, `HER-13-01/01B` **PASS**, `HER-13-02` **PASS**, `HER-12-A` **PASS**, `HER-12-1` **PASS**; 120stránková kniha ve virtualizovaném filmovém pásu `< 250 ms` s 0 dětskými ovládacími prvky; vizuální kontrola snímků `artifacts/her14-shots/` **PASS**; izolovaný kandidát `artifacts/heritage-1.4.0/run-candidate.cmd` ověřen (guard `64`, start + `.candidate.lock` + čisté ukončení `0`, restart `0`).
- **Neprovedeno (NOT RUN):** velkoobjemový benchmark 3 000 / 10 000 záznamů, fyzické drag & drop z Průzkumníku Windows a přenositelnost na čistém Windows bez SDK.

**Autorský verdikt:** **GO** pro nezávislé review a praktické vyzkoušení kandidáta před případným vydáním Heritage 1.4.0.

### Vydání Heritage 1.4.0 (25. 12. 2026) — blok E

**Stav: RELEASED.** Kód byl sloučen do `main` a podle předávacího reportu implementačního agenta publikován do produkčního `artifacts/current` (Release win-x64, self-contained).

- Realizační větev `feature/heritage-1.4` @ `188f0d6`; merge [`170e55b4777093dd76f03d4c23af49128404343d`](https://github.com/Boomhomer/RadimHub/commit/170e55b4777093dd76f03d4c23af49128404343d) na `main`, ověřeno na GitHubu.
- Heritage 1.3.0 → **1.4.0**; Archivist.Data 1.2.0 → **1.3.0**; Shell zůstává **0.15.1**. Ověřeno proti verzím `.csproj` a [MODULE_VERSIONING.md](MODULE_VERSIONING.md). [Changelog Heritage](../src/Modules/Archivist/CHANGELOG.md) obsahuje vydání 1.4.0.
- Realizační agent oznámil odstranění dokončených worktrees HER12/HER13/HER14/Singularity a dočasného kandidáta 1.2.1; původní data a historické artefakty nebyly podle předání plošně odstraňovány. Místní úklid ani lokální binárky nelze nezávisle potvrdit z GitHubu. Cesty kandidátů a screenshotů v historickém reportu výše nejsou příslibem jejich další dostupnosti; při potřebě je regenerovat z příslušného commitu.

**Produkční soubory dle reportu agenta (lokální kontrola Ruby neprovedena):**

| Soubor | Verze | SHA-256 |
| --- | --- | --- |
| RadimHub.Shell.exe | 0.15.1 | `70AB72C877439A0EA65873035B47EADF4A7EE6C3A8543E96581A3D0EFB24FB77` |
| RadimHub.Archivist.dll | 1.4.0 | `4577C093853FABF5101115BDDB091B051716E63EB42C33CEA409734BA5EEA92A` |
| RadimHub.Archivist.Data.dll | 1.3.0 | `658B80A501945329357AAE15BAF798CFE0B72851648706728FE36A911D3B4C77` |

**Převzaté výsledky kvalifikace:** Release build 0 chyb/0 varování; HER-14, HER-13-01/01B, HER-13-02, HER-12-A a HER-12-1 PASS; 120stránkový filmový pás pod 250 ms, vizuální autorská kontrola PASS, izolovaný startup a restart PASS (viz Blok D). Závěrečný dokumentační zápis tyto testy neopakuje ani nepovyšuje na nezávislé review.

**NOT RUN / nedoloženo:** benchmark 3 000/10 000 záznamů, skutečný drag & drop z Průzkumníku, přenositelnost na čistém Windows bez SDK zůstávají NOT RUN. Nezávislé review, praktické ověření skutečného leporela, úplná závěrečná regrese a explicitní rozhodnutí k případným výjimkám nejsou v dostupném předávacím reportu doložené; jejich výsledek proto není označen jako PASS. Stav RELEASED je konstatování skutečně provedeného vydání, nikoliv nový bezpodmínečný kvalifikační verdikt. Původní akceptační checklist zůstává historickou definicí rozsahu, nikoliv potvrzením každého jednotlivého testu.

**Další krok:** prakticky vyzkoušet běžnou pohlednici a skutečné vícestránkové leporelo; případné zjištěné vady řešit cíleně v další opravě. Rozhodnutí o odložených ověřeních a případných výjimkách náleží uživateli podle AGENTS.md.
