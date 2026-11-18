# Image Converter — E1a: CSV a distribuční blokátory

Základ `74c7be1330ec46e7ae7c8ae88995ce77774b3c6c`, větev
`feature/image-converter-0.2.0`. E1 byla schválena. E1a implementuje schválenou
CSV variantu A a doplňuje konkrétní podklady pro rozhodnutí o distribuci.
**E2, verze 0.2.0, release a merge do main nejsou součástí práce.**

## Produkční diff a bezpečnostní chování

Jediný změněný produkční soubor je
`src/RadimHub.ImageProcessing/ImageBatchCsvExporter.cs`.
[Přesný diff](evidence/image-converter-e1a/production.patch) a
[ověřené hranice zdrojů](evidence/image-converter-e1a/source-boundaries.json).

- Nová kontrola prochází všech 34 výsledných buněk všech záznamů immutable
  snapshotu **před BatchPlan, vytvořením temp a zápisem CSV**.
- NFKC vzniká jen jako analytická kopie. Po úvodním whitespace se odmítají
  ASCII `=`, `+`, `-`, `@`, včetně fullwidth a dalších NFKC ekvivalentů.
  Úvodní Unicode Control/Format znaky se konzervativně odmítají i tehdy,
  když za nimi není vzorec. Prochází se Unicode Rune, tedy i supplementary
  format znaky. Neplatné UTF-16 se odmítne se stejným kontextem.
- Chyba má stávající kód `InvalidOptions`, číslo řádku a název sloupce,
  srozumitelný důvod a informaci, že report nevznikl. Číslo je **pořadí CSV
  záznamu včetně hlavičky**: první datový je 2; nejde o fyzický textový řádek
  uvnitř víceřádkového pole. Nedůvěryhodná hodnota se do zprávy nekopíruje.
- Pole se nemění, nepřidává se apostrof/TAB/mezera ani formula wrapper.
  Hlavička, pořadí a původní `Values` jsou porovnány se základem a shodné:
  34 sloupců, UTF-8 BOM, středník, quoting a CRLF zůstávají.
- Původní publisher, no-replace, 64MiB limit zápisu, ochrana zdrojů/výsledků,
  flush, cancel a cleanup se nemění. Při vadném posledním záznamu nevzniká
  ani výstupní složka. Nevzniká raw režim ani XLSX.

Kontrola je konzervativní ochrana známých prefixů, **ne univerzální záruka pro
všechny tabulkové programy, locale a následné ukládání**. Může odmítnout i
legitimní text začínající mínusem nebo řídicím znakem. Uvnitř korektně quoted
pole zůstávají CRLF, uvozovky a středníky přesně zachované.

## Nové testy a skutečné regrese

Nová `CsvSafetyTests` ověřuje všech osm nedůvěryhodných textových sloupců:
Název, Zdrojová cesta, Kořen importu, Požadovaný cíl, Skutečný výstup, Chyba,
Detail, Varování. 27 vektorů na sloupec = **216 odmítnutí**, jednotlivé UTF-16
kódy a chyby jsou v [JSON](evidence/image-converter-e1a/csv-safety.json).
Zahrnuty jsou přímé prefixy, mezery/NBSP/Unicode whitespace, TAB/CR/LF/NUL,
BOM/ZWSP/word joiner/bidi control, supplementary format znak, fullwidth,
NFKC kompatibilní plus a neplatné surrogate jednotky.

Další scénáře: kompletní immutable snapshot i při vymazání caller kolekce,
vadný poslední záznam / správný řádek a sloupec, žádná publikace ani temp,
bezpečné Unicode hodnoty beze změny, UTF-8/34 polí/quotes/CRLF, zachování
existujících CSV, obrazových výsledků, originálů a hardlink aliasu, zrušený token.
Původní D2 assertions pro cancel při skutečném zápisu, souběžnou publikaci,
no-replace a ochranu souborů byly znovu spuštěny beze změny.

UI test přes skutečný modul konvertuje `=1+1.png`, poté odmítne CSV v obou
motivech. TaskService eviduje selhání exportu, plné znění je dostupné v
AccessibleDescription, hotový obrázek i zdroj mají stejný SHA-256 a temp
nezůstává. Neprovádí se redesign ani jiná kosmetická úprava UI.

| Nově provedená sada | Výsledek |
| --- | --- |
| Release build | 0 errors / 0 warnings |
| CSV safety | 12/12 |
| Původní D2 engine včetně CSV | 18/18 |
| D2 UI + nový CSV rejection test | 22/22 |
| Izolovaný skutečný Excel probe | 1/1 |
| Celkem nově spuštěné testy | **53/53** |

[Úplné logy a JSON evidence](evidence/image-converter-e1a/README.md).
Při přípravě nové fixture byl opraven chybný předpoklad, že superscript minus
U+207B normalizuje na ASCII `-`: skutečný výsledek je U+2212. Případ je nyní
ověřen jako bezpečná hodnota beze změny. Produkční detektor kvůli tomu nebyl
oslaben a žádná původní bezpečnostní assertion nebyla změněna. První vývojové
selhání je v evidenci oddělené od konečného výsledku.

### Excel

Aktuální exporter už nesmí vyrobit nebezpečný vzorek původního D2d probe.
Probe proto nejprve ověří odmítnutí a nepřítomnost souboru; teprve potom
**ručně sestaví soukromou testovací fixture** obsahující pouze `=1+1`.
To není raw exportní funkce aplikace. Původní Excel assertions zůstaly:
General import vyhodnotí neškodný vzorec na 2, explicitní Text zachová doslovný
řetězec. Probe ověřil nový prázdný Excel PID, vypnul makra/events/update links,
pracoval jen se svými soubory a nezměnil jejich hash. Soukromou instanci ukončil.
Excel 16.0 build 20527; nové [důkazy](evidence/image-converter-e1a/excel-probe.json)
jsou oddělené od historické evidence D2d.

### Co se znovu nespouštělo

Podle dřívějšího pokynu se neopakují nedotčené A/B transformace, C zátěž,
D3b geometrie ani E1 soak. Jejich konkrétní důkazy zůstávají převzaté z E1.
Konverzní kód, čtyři formáty, native DLL, balíčky, TaskService a kontrakty se
nemění; nově provedené D2/UI scénáře navíc stále používají skutečné konverze.
Celých 383 regresí nebylo znovu spuštěno a **neoznačují se za nově plně zelené**.

## Distribuční varianty a stav blokátoru

Nový [rozhodovací dokument](IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md)
rozlišuje A zachování balíčku se skutečným source/object relink kitem,
B nezávislý rebuild/relink a C dynamické nebo minimalizované dependency builds
a případný jiný AVIF backend. Uvádí konkrétní povinnosti, kroky, rizika,
orientační pracnost a doporučení.

Doloženo: tři build archivy mají shodný hash se 42archivovým manifestem B;
Windows recipe je statická, Native linker explicitně připojuje `.lib` a
aktuální PE nemá samostatné LGPL knihovny v importech ani delay importech.
Získán baseline 702 exportů včetně ordinalů pro budoucí ABI kontrolu.
Klasifikace vychází z grantů knihovních hlaviček/COPYRIGHT, ne jen Notice:
liblzma je 0BSD, Cairo má LGPL/MPL, LibRaw LGPL/CDDL; příklady libheif pod MIT
nepřelicencovávají samotnou knihovnu. Závazky libheif pro AVIF tím nezmizí.

**Rebuild nebyl proveden**, potřebný MSVC/MSBuild host není k dispozici.
Nejsou dodány vendor objekty ani prokázaný uživatelsky použitelný relink kit.
Zdrojová cesta může být alternativou k `.obj`, musí ale opravdu umožnit
úpravu/relink a splnit konkrétní použité licence. Nahraditelnost celé DLL
neprokazuje nahraditelnost jejích statických LGPL částí. Distribuce se proto
neoznačuje za licenčně připravenou a významná změna modelu se neimplementuje.

## Aktuální blokátory E2 a další krok

| Bod | Stav po E1a |
| --- | --- |
| Výchozí CSV formula prefix guard | Implementováno a otestováno; čeká na nezávislé review E1a |
| Licenční a distribuční řešení | Stále blokující: skutečný relink/source kit, doložení jeho použitelnosti a případné právní posouzení |
| Symlink scénáře na tomto hostu | Znovu zjištěn Win32 1314 při tvorbě fixture; engine scénáře zde nadále neověřené, původní testy zachovány |
| Skutečný vzdálený SMB / C4d | Neověřené; remote profil zůstává neaktivní, není podmínkou samotné místní funkčnosti |
| Fyzická DPI, monitory, ruční pickery/Explorer, hodinová endurance | Zůstávají přiznaná omezení E1; E1a je neuzavírá |

Historický úspěch symlink testů není nově provedený výsledek. Nová diagnostika
jen ověřila dostupnost fixture bez změn systémových práv, registru nebo
Developer Mode. Není dodaný jiný oprávněný runner.

Doporučený další krok: nezávislé review CSV změny a distribučního dokumentu;
potom zpřístupnit vhodný build host pro ověření B při zachování současné
technické varianty A. Volbu jiné varianty C schválit samostatně.

## Vlastní code review a předání

Kontrola potvrdila jediný produkční diff, nezměněné Headers/Values a publisher,
žádný nový parametr raw exportu a žádnou tichou transformaci hodnot. Kontrola
probíhá uvnitř původního worker Tasku, ne na UI vlákně; kontroluje cancellation
před buňkou i po normalizaci. Error nevrací nebezpečný payload. Číslo řádku má
výslovnou konvenci včetně hlavičky. Testy neprohlašují cancel za úspěšný export.

Zachovány balíčky, engine, bezpečnostní mechanismy, metadata projektů,
Image Converter 0.1.0, Shell 0.2.0 a Rozcestník 1.11.0 / schéma 4.
Po samostatném commitu a push se ověří vzdálený HEAD a čistý pracovní strom.
Pak práce končí pro nezávislé review; E2, release ani merge se nezahajují.
