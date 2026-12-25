# Image Converter

## 0.10.1 – 2026-12-25

- Přechod úloh konverze na `ITaskService.StartTracked` s přesným stavem dokončení/zrušení/chyby (`PLAT-F04`) a integrace s dvoufázovým bezpečným ukončováním Shellu (`PLAT-F01`).

## 0.10.0 – 2026-12-18

Etapa **PRISM-PC (Performance & Capacity)**:

- **Rychlý start (PF-01):** líná inicializace rozšířených záložek a editorů kroků v `ConverterSettingsPanel` (odložené `WireAdvanced()` a čistý doménový stav nastavení). Otevření Prismu v Release sestavení zrychleno o **61,2 % – 71,9 %** (medián 2 043–2 190 ms → 595–794 ms; samotný `ConverterSettingsPanel` −96,6 %, počet prvků při startu 409 → 76).
- **Vyšší kapacita konverzí (`RadimHub.ImageProcessing` 0.3.0):** sjednocené limity až do 1 GiB vstupu, 2 GiB výstupu, 250 Mpx a 32 768 px na stranu (`WebP` 16 383 px), zvýšené rozmezí rozměrů a cílové velikosti v profilech i editorech, oddělené limity náhledu (`PreviewDefault`) a přesnější česká diagnostika limitů a prostředků.
- **Zbývající kapacitní omezení:** maxima jsou horními stropy, nikoli zárukou zpracování libovolné kombinace na omezeném hardwaru; formát WebP zůstává omezen kodekem na 16 383 × 16 383 px; operace podléhají dostupné RAM a volnému místu na disku s 2 GiB rezervou (při nedostatku jsou bezpečně odmítnuty); původní uživatelský ~15 MB PNG soubor nebyl k dispozici.

## 0.9.0 – 2026-12-16

- Správa profilů přímo v Prismu (SET-B): Přejmenovat, Duplikovat, Nastavit jako výchozí / Zrušit výchozí, Odstranit, Exportovat a Importovat s řešením konfliktů; formát profilů beze změny. Centrální stránka Profily v Nastavení odpadla.
- Nový vektorový artwork Prismu (SET-R17).

## 0.8.0 – 2026-12-13

- Úplná sada cílů obnovy Prismu (profily, plocha a podklady) pro obnovu záloh V2 způsobem Nahradit.

## 0.7.0 – 2026-12-09

Modernizace Prismu IC-B až IC-F (RH-003 až RH-006, RH-023 až RH-026, RH-028, RH-051, relevantní část RH-042 a RH-045, RH-070, RH-073 až RH-076).

- **Pipeline (IC-B):** volitelná posloupnost úprav nad pevnou kostrou (načtení, úpravy, kódování), změna pořadí, vypnutí a parametry každého kroku; orchestrace konverze nezávislá na UI (`PrismConversionService`). Profily ve formátu v2 s jednosměrnou migrací a ověřenou kopií původních dat.
- **Geometrie a nastavení (IC-C):** rozměry (nejdelší a nejkratší strana, šířka, výška, pevné rozměry, procenta, poměr stran, nezvětšovat), ruční a automatický ořez, plátno, okraje, výplň a kotvy, volba algoritmu převzorkování pro každou změnu rozměru; rozšířená nastavení jako nemodální panel s editorem vybraného kroku.
- **Grafika a velikost výstupu (IC-D):** knihovna grafických podkladů se spravovanými kopiemi, krok Vložit grafiku, balíček profilu s podklady a jejich záloha a obnova; volitelná cílová velikost souboru (JPEG, ztrátový WebP, AVIF) s omezeným počtem pokusů a varováním nebo nezveřejněním při nedosažení.
- **Náhled a ořez (IC-E1, IC-E2):** náhled skutečného výsledku z enginu, porovnání originálu a výsledku (vedle sebe, dělicí čára, 1:1, posun) a grafický editor ořezu nad náhledem se zamknutím poměru a ovládáním klávesnicí.
- **Názvy a přejmenování (IC-E3, IC-E4):** šablony výstupních názvů s proměnnými, hromadné přejmenování zdrojů s kontrolou identity, kolizí, výměn a cyklů, plán dávky bez zápisu (cíle, kolize, rozměry, chyby) a spuštění dávky z plánu.
- **Import (IC-E5):** import obrázků z URL přes sdílené ImageDownloading s jeho limity a evidencí stažených souborů se SHA-256; vestavěné předvolby Produktová fotografie a Energetický štítek odlišené od uživatelských profilů.
- **Pracovní seznam (IC-E6):** seznam souborů a poslední výsledky přetrvají zavření záložky i restart (`worklist.json` s revizemi), změněné a chybějící zdroje se označí, dokončené ani přerušené dávky se samy znovu nespustí.
- **Vyhledávání a akce (IC-E7):** hledání, filtry stavu a formátu, rozsah dávky (celý seznam, zobrazené, vybrané) s počtem zdrojů před spuštěním a kontextové akce otevřít a zobrazit originál či výsledek v Průzkumníku.
- **Bezpečnost:** ochrana originálů a publikovaných výsledků, neměnný rozsah spuštěné dávky, záznam startu dávky a obnova po přerušení, koordinace se zálohou a obnovou, úklid spravovaného úložiště.
- Žádná nová funkce v IC-F; závěrečná stabilizace a kvalifikace, oprava souběžné rezervace názvu je v RadimHub.ImageProcessing 0.2.0.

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
