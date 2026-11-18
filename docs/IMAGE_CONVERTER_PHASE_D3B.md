# Image Converter — cílená korekce D3b

Základ `fa45330ab88422e34fb1c8d8f3173ad9749e05e3`, větev
`feature/image-converter-0.2.0`. Verze modulu zůstává 0.1.0.

## Rozsah a zjištění

1. **Stav hned za názvem:** změněn pouze `ColumnHeader.DisplayIndex`.
   Všech sedm údajů, jejich logické indexy, virtuální načítání, handlery řazení
   a šířky zůstaly zachovány. Při 1440 × 900 client px je celý sloupec Stav
   ve výchozím viewportu v obou motivech; ostatní údaje jsou nadále dostupné.
2. **Kontrast deaktivovaných popisků:** lokální `ConverterLabel` vykresluje
   tematickou barvu textu místo systémové disabled šedi. Používá se pouze
   pro popisky nastavení konvertoru. `Enabled` popisků i vstupů se nadále
   dědí z deaktivovaného rodiče; konverzní nastavení ani zámek se nemění.
3. **„Pracuji“ / „Probíhá“ po dávce:** původní `results.png` ve spodní liště
   výslovně ukazuje `Náhled · atelier-01.png: Probíhá`, nikoli běžící konverzi.
   Screenshotový scénář po `Finish` vybírá jiný obrázek a vyžádá nový náhled.
   Čekal pouze na bitmapu v modulu, zatímco Shell obnovuje stav samostatným
   timerem po 150 ms. Živý test podržel skutečný nový náhled přes existující
   testovací gate: dávka byla dokončená, TaskService evidoval běžící náhled
   a Shell správně hlásil práci. Po uvolnění náhledu se bez zásahu do produkce
   přepnul na Připraveno / Náhled: Dokončeno. **Chyba aktualizace UI nebyla
   prokázána.** Opravena je pouze podmínka screenshotu: čeká na dokončení
   úloh, převzetí náhledu i skutečné obnovení stavové lišty.

Produkční diff je omezen na tři soubory prezentační vrstvy. Engine,
Batch partial, WorkspaceJobs, TaskService, konverzní hodnoty, retry, CSV,
publikace a bezpečnostní mechanismy zůstávají beze změny.

## Ověření a reprodukce

```cmd
tests\RadimHub.Tests\run-image-redesign.cmd
```

Přidány tři cílené UI testy: viditelné bounds Stavu a obousměrné řazení
všech sedmi sloupců, rastrový kontrast deaktivovaných popisků alespoň 4.5:1
během skutečné nativní dávky, dokončená dávka s novým náhledem a následné
ustálení skutečného Shell statusu. Původní assertion zůstávají zachované.

Výsledky úplného běhu a aktualizované skutečné PrintWindow screenshoty jsou
v [evidenci D3b](evidence/image-converter-d3b/README.md).
Release build: **0 warnings / 0 errors**. Spuštěno všech **383** regresí:
**381 prošlo, 2 selhaly** v původních C1 symlink scénářích při
CreateSymbolicLinkW (Win32 1314, chybějící oprávnění Windows).
Žádné další selhání; D3 včetně tří nových D3b testů **16/16**.
Nejde tedy o plně zelenou akceptaci; symlink scénáře je třeba zopakovat
v prostředí s příslušným oprávněním. Zámky a bezpečnostní assertion zůstaly.

Zdejší fyzické monitory mají 1920 × 1080 při 96 DPI. První cílený běh
odhalil původní předpoklad většího monitoru: 125% snímek normálního okna
se nevešel na obrazovku. Všech 48 geometrických kombinací zůstává testováno;
škálované screenshoty se pořizují z minima pouze tehdy, vejde-li se celé.
Na tomto desktopu vznikají 125% a 150% snímky minima, nikoli 200% snímky.
To není kvalifikace fyzického DPI ani přechodů mezi monitory. Běžné snímky
jsou 1440 × 900 client px, minimum 840 × 600 vnějších px.

Po samostatném commitu práce končí pro nezávislé review D3b. Fáze E
nebyla zahájena; žádné otevřené distribuční, CSV ani SMB otázky se zde neřeší.
