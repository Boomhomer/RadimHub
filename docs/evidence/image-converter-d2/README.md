# Přijatá evidence D2

Základ `775c5d0a60f2b82ddfd9dd642c353cf7c92e6c0e`, pracovní větev
`feature/image-converter-0.2.0`, Windows x64 / .NET 10.
[Technický report](../../IMAGE_CONVERTER_PHASE_D2.md).

`acceptance.log` obsahuje skutečný společný běh: locked restore, Release build
bez warnings / errors a osm zelených skupin:

| Skupina | Výsledek |
| --- | --- |
| C37 | 37/37 |
| B119 | 119/119 |
| service61 | 61/61 |
| UI47 | 47/47 |
| C4 | 21/21 |
| D1 | 29/29 |
| D2 knihovna | 18/18 |
| D2 skutečné UI | 22/22 |

- `c37.json`, `b119.json`, `c4.json`, `d2-engine.json`: strukturované výsledky
  právě tohoto běhu, ne staré self-contained binárky.
- `d2-ui-evidence.json`: skrytý průběh → 180/180 Completed; explicitní cancel
  → 240 Canceled; skutečný Close aplikace → 2 Completed + 298 Canceled,
  TaskService quiescent, peak pracovníků 2 a fronty 8. Po návratu nejsou vlastní
  nedokončené temp a zdroje lze výlučně otevřít. Jde o malé syntetické PNG / AVIF,
  nikoli o konstantní latenci rušení všech codeců.
- `d1-measurements.json`: znovu provedená zátěž 5 000 skutečných PNG: import /
  inspekce 16 650,902 ms, řazení 18,921 ms, UI heartbeat 986 ticků / mezera max.
  125 ms, 84 kontrol před i po, žádné řádkové bitmapy. Náhled 24Mpx 1 677,730 ms.
  Při 40 výměnách GDI 91 → 87, process handles 645 → 644.
- `results-dark.png`, `results-light.png`, `progress-dark.png`,
  `progress-light.png`: skutečné PrintWindow zobrazených formulářů. Hlavní
  client 1440 × 900, 100 % DPI. `minimum.png` a `minimum-layout.json` kontrolují
  skutečné minimum okna; velmi kompaktní náhled lze zvětšit splitterem nebo
  úplný text otevřít samostatně. Žádné osobní fotografie, žádné mockupy.
- `source-sha256.json`: 65 přímých zdrojových / testovacích vstupů, SHA-256 po
  normalizaci CRLF na LF. Chráněné projekty a verze jsou porovnány se základem.

C4 loopback v tomto běhu: 1 vítěz, 10 kolizí a 1 Access Denied. Probe tudíž
nepovolil no-replace publikaci; síťové output operace byly správně odmítnuty
a SMB stress se nespustil. Source SHA před / po je shodné:
`53055B6A93758356059AC2FE4D44CD0B065BCC4D428CDBCC229D90AE47C42C0B`.
Produkční remote profil je vypnutý, cross-host výpadky nebyly ověřeny a C4d
zůstává otevřená. Syntetické PublicationUncertain v UI testu nejsou skutečný SMB
výpadek. Fyzické přechody DPI, ruční systémové dialogy a LGPL gate zůstávají
výslovně omezené v reportu.

Reprodukce:

```cmd
tests\RadimHub.Tests\run-image-batch-ui.cmd
```
