# D3b — skutečná evidence

Základ `fa45330ab88422e34fb1c8d8f3173ad9749e05e3`, Windows x64,
.NET 10, Release, fyzické monitory 1920 × 1080 / 96 DPI.
Použity izolované syntetické obrázky, bez osobních fotografií.

[Report a rozsah](../../IMAGE_CONVERTER_PHASE_D3B.md).

## Úplné regrese

`acceptance.log` obsahuje locked restore, build a počáteční běh standardního
`tests\RadimHub.Tests\run-image-redesign.cmd`. Runner se zastavil po C37:
**35 prošlo, 2 selhaly** při vytváření symlinků. První hlásí Win32 1314
(chybějící oprávnění); druhý selhal na stejné operaci CreateSymbolicLinkW.
Nejde o selhání konverze. Tyto testy ani engine nebyly upraveny, přeskočeny
nebo nahrazeny. Nastavení oprávnění Windows se neměnilo.

`remaining-regressions.log` obsahuje všechny zbývající příkazy tohoto runneru
spuštěné jednotlivě po jeho zastavení. Úplný běh tedy nelze označit za zelený.
`regression-results.json` shrnuje skutečné výsledky obou logů.

Celkem **381/383 prošlo**, **2 selhaly** výše uvedeným omezením prostředí.
Release build: **0 warnings / 0 errors**.

| Sada | Prošlo / celkem |
| --- | --- |
| C37 | 35/37 |
| B119 | 119/119 |
| Služby | 61/61 |
| Shell / Rozcestník UI | 47/47 |
| C4 | 21/21 |
| D1 | 29/29 |
| D2 engine / UI | 18/18 / 22/22 |
| D2d engine / UI | 8/8 / 5/5 |
| D3 + D3b UI | 16/16 |

`d3b-ui.json` obsahuje bounds Stavu v obou motivech, kontrast skutečně
vykreslených deaktivovaných popisků, snapshoty TaskService při dokončené
dávce s běžícím náhledem i po jeho dokončení, 48 geometrických kombinací,
skutečné DeviceDpi, průběh, výsledky a SHA-256 výstupů screenshotové dávky.

## Aktualizované screenshoty

PrintWindow ze zobrazeného skutečného MainForm; bez montáže nebo generování UI.

- [Základ Dark](basic-dark.png), [základ Light](basic-light.png).
- [Panel Dark](advanced-dark.png), [panel Light](advanced-light.png).
- [Probíhající konverze](progress.png): čitelné deaktivované popisky, viditelný Stav.
- [Dokončená dávka](results.png): Stav Dokončeno, Shell Připraveno, náhled Dokončeno.
- [Minimum](minimum.png).
- Logicky škálované minimum: [125 Dark](logical-125-dark.png),
  [125 Light](logical-125-light.png), [150 Dark](logical-150-dark.png),
  [150 Light](logical-150-light.png).

Běžné snímky mají 1440 × 900 client px. Skutečné minimum je 840 × 600
vnějších px. 200% minimum se na tento monitor nevejde, jeho screenshot se
nevydává za ověřený. Geometrie se přesto testuje i při 200 %; nejde o změnu
fyzického DPI ani kvalifikaci přechodů mezi monitory.

Fáze E nebyla zahájena. Po samostatném commitu je práce zastavena pro review.
