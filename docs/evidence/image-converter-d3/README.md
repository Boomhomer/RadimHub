# D3 — skutečné testovací důkazy

Základ `4e67e41edde4c297c3232d7fbd5ce43d820f13e2`, Windows x64, Release,
pracovní větev `feature/image-converter-0.2.0`. Použity pouze vlastní dočasné
syntetické obrázky. Bez PowerShellu a osobních dat.

Reprodukce celého běhu:

```cmd
tests\RadimHub.Tests\run-image-redesign.cmd
```

`acceptance.log` obsahuje locked restore, Release build a celý řetězec
**380/380**: C37 37, B119 119, service61 61, UI47 47, C4 21, D1 29,
D2 engine 18, D2 UI 22, D2d engine 8, D2d UI 5, D3 UI 13. Build:
**0 warnings / 0 errors**. `regression-results.json` shrnuje stejné skupiny,
nikoli samostatný dodatečný běh. D3 nevyžaduje instalovaný Excel a předchozí
volitelný COM probe zde není znovu započítán.

| Důkaz | Obsah |
| --- | --- |
| [acceptance.log](acceptance.log) | Úplný skutečný společný běh, všechny původní i nové assertion |
| [regression-results.json](regression-results.json) | Počty a nedotčené hranice projektů / verzí |
| [d3-ui.json](d3-ui.json) | Skutečný cancel, 48 layout kombinací, DeviceDpi, živé bounds panelu, výsledky a SHA-256 screenshotové dávky |
| [d1-measurements.json](d1-measurements.json) | Nově opakovaná 5 000 souborová zátěž, heartbeat, preview, handles, motivy |
| [d2d-engine.json](d2d-engine.json) | Nově opakovaných 8 scénářů stabilních root labelů včetně SHA-256 |
| [d2d-ui.json](d2d-ui.json) | Nově opakovaných 5 skutečných UI retry scénářů |
| [source-sha256.json](source-sha256.json) | SHA-256 vstupních zdrojů / projektů / runnerů, CRLF normalizováno na LF |

## Snímky skutečné aplikace

- [Dark základ](basic-dark.png) a [Light základ](basic-light.png).
- [Dark panel](advanced-dark.png) a [Light panel](advanced-light.png).
- [Probíhající konverze](progress.png), [dokončené výsledky](results.png)
  a [skutečné minimum okna](minimum.png).
- Logicky škálované živé formuláře s odpovídajícím písmem:
  [125 Dark](logical-125-dark.png), [125 Light](logical-125-light.png),
  [150 Dark](logical-150-dark.png), [150 Light](logical-150-light.png),
  [200 Dark](logical-200-dark.png), [200 Light](logical-200-light.png).

PrintWindow ze zobrazeného MainForm, client area, bez montáže nebo generovaného
UI. Základ je 1440 × 900 client px při skutečných 96 DPI; minimální screenshot
používá skutečné MinimumSize hlavního okna 840 × 600 vnějších px.
Logické měřítko upravuje bounds i fonty existujících kontrol, nemění globální
nastavení Windows. Nelze je vydávat za skutečná fyzická 120 / 144 / 192 DPI
ani přechody mezi monitory; ty zůstávají neověřené.
Snímky 200 % zachycují škálované minimum, které se celé vejde na skutečný
desktop. Větší logická 200% geometrie se testuje zvlášť; její části mimo monitor
se nevydávají za úspěšný screenshot. Capture odmítne client oblast mimo monitor.

## Co tyto důkazy netvrdí

Pozdní 100% progress v novém testu je výslovně prezentační injekce při stále
živé reálné úloze, nikoli mock dokončení nativních pracovníků. Původní skutečné
cancel / cleanup / close scénáře z B, C a D2 běží vedle toho beze změny.
Nativní file pickery / uživatelský Explorer nejsou ručně kvalifikované.
Lokální C4 testy neprokazují produkční SMB: C4d zůstává otevřená. CSV politika
a známé formula riziko, LGPL a nezávislý native rebuild zůstávají nedotčené.
Fáze E nebyla zahájena.
