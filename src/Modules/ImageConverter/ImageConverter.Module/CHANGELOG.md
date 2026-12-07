# Image Converter

## 0.6.0 – 2026-12-06

- Modul se zobrazuje jako Prism s popisem „Konverze a úpravy obrázků.“ (RH-066 RadimNexus); ID a data se nemění.
- V prázdném místě pod řádky seznamu obrázků se zobrazuje tlumený motiv pracovní plochy (RN-05); pod řádky ani textem nikdy neleží.
- Zavření záložky v RadimNexusu uloží pracovní nastavení, nebo zavření odmítne při otevřených rozšířených nastaveních, běžící dávce nebo exportu CSV a při neuložitelném nastavení. Dávková služba a profily zůstávají, pracovní plocha se uvolní.

## 0.5.0 – 2026-12-05

- Pojmenované pracovní profily s výchozím a posledním použitým profilem, výběrem nad nastavením konverze, explicitním uložením a správou v Nastavení › Profily.
- Dosavadní nastavení se jednorázově převede do prvního profilu. Původní soubor se nemění a jeho ověřená kopie zůstane ve složce `migration`.
- Profily a nastavení jsou součástí globální zálohy a obnovy RadimHubu.

## 0.4.1

- Obrázky s metadaty z Photoshopu, která obsahují historii úprav, se už neodmítají jako poškozené („Obrazový engine ohlásil poškozený nebo neplatný vstup“). Oprava je v `RadimHub.ImageProcessing` 0.1.1.

## 0.4.0

- Při shodě s existujícím výstupem se konvertor ve výchozím nastavení zeptá na přepsání. Dialog ukazuje úplnou cestu a umožňuje přepsat, přeskočit nebo zrušit dávku. Rozhodnutí o přepisu nebo přeskočení lze použít pro další shody v téže dávce.
- Ořez bílých okrajů odstraní i plně průhledné okraje. Částečně průhledné pixely se počítají jako obsah.

## 0.3.0

- Sdílené ovládací prvky a kompaktní virtuální seznam sjednocují vzhled obou motivů. Seznam ukazuje všechny přidané položky přímo pod akcemi dávky. Vyhledávání a stavové filtry byly odstraněny.

## 0.2.0

- Dávkové konverze podporují průběh, zrušení, opakování vybraných chyb a export výsledků do CSV.
- Rozšířená nastavení sdružují kompresi, rozměry, ořez, metadata a organizaci výstupu.
- Převod podporuje JPEG, PNG, WebP, AVIF, BMP, statický GIF a klasický TIFF včetně vícestránkových dokumentů.
- Výsledky lze uložit do podsložky u každého originálu, do vybrané složky s volitelným zachováním struktury nebo přímo vedle originálů.
- Sestavení je určeno pro místní testování na Windows x64. Pro veřejnou distribuci nadále platí [podmínky pro nativní knihovny](../../../../docs/IMAGE_CONVERTER_RC_DISTRIBUTION.md). Produkční zápis na SMB zůstává nepodporovaný.

## 0.1.0

- E2: lokální Windows x64 kandidát pro cílovou 0.2.0. Publish používá
  původní Magick.NET 15.1.0, uživatelský návod D3b a distribuční doprovod.
  E1a odmítá nebezpečné CSV buňky před publikací reportu; E1b doložila
  samostatnou uživatelskou náhradu libheif v přelinkované DLL.

- D3b: Stav je viditelný hned za názvem souboru; deaktivované popisky
  nastavení zachovávají kontrast. Výsledkový screenshot čeká také na nový
  náhled a obnovení Shell statusu; produkční chyba aktualizace se nepotvrdila.
  Engine, nastavení, retry, CSV a bezpečnostní mechanismy beze změny.

- D3: stručný sidebar, nabídky Přidat / Další, pravý překryvný panel původních
  pokročilých voleb a výstupní řádek. Jediný model nastavení, Escape / X a focus.
  Větší náhled vedle virtuálního seznamu, adaptace malého okna a zachované
  uživatelské poměry. Integrovaný průběh a kontextové rušení čekají na původní
  TaskService / Completion. Engine, retry, CSV a verze se nemění.

- D2d: retry nese immutable mapu všech původních importních kořenů a labelů,
  nezávislou na výběru / filtrech. Změněná identita kořene se odmítne. Ani
  Overwrite druhého stejně pojmenovaného kořene nesmí zasáhnout první výsledek.
- Skutečné Excel ověření potvrdilo formula injection i v quoted CSV; samostatný
  návrh neprovádí tichou změnu exportovaných hodnot. Produkční CSV politika
  čeká na rozhodnutí, soubor nelze považovat za bezpečný pro dvojklik v Excelu.

- D2a–D2c: skutečné Spustit / Zrušit přes TaskService, immutable snímek pouze
  připravených souborů s kořeny importu a ochrana všech zbývajících originálů
  také při retry. Nová kontrola zdrojů i cílového úložiště před prvním zápisem.
- Kompaktní a neblokující detailní průběh, skutečné výstupní cesty, chyby,
  výsledkové filtry, opakování vybraných chyb a otevření skutečné cílové složky.
  Neurčitá publikace blokuje nové spuštění do ručního ověření / odstranění řádku.
- UTF-8 CSV se středníkem, úplným quotingem a pouze novým atomicky publikovaným
  souborem; žádné přepsání originálu nebo existujícího reportu.
- Opraven výběr dočasně skrytý filtrem, úplný přístupný detail chyb a minimum
  okna. Uživatel může měnit poměr seznamu / náhledu. Verze zůstává 0.1.0.

- D1 nahrazuje placeholder pracovní plochou: soubory / složky / rekurze /
  drag-drop, fyzická deduplikace knihovnou, virtuální seznam, hledání, filtry,
  řazení a multivýběr. Nastavení používá modely knihovny; sedm režimů rozměrů,
  metadata / GPS, komprese, ořez, struktura a bezpečná výchozí politika Skip.
- Jeden asynchronní náhled přes existující engine, ochrana proti starému
  výsledku, skutečně evidovaný import / náhled a bezpečné ukončení.
- Sdílená původní identita, oba motivy, zachování stavu po navigaci. Verze
  zůstává 0.1.0; skutečné spuštění a výsledky nyní doplňuje D2.
- Adaptér fáze C zůstává zachován; produkční SMB čeká na C4d a LGPL
  distribuční podmínky zůstávají otevřené. D1 je nepovažuje za vyřešené.
