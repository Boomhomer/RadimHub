# Evidence D2d

Výchozí commit `e4a289d7cf7f40ffc437cfb4b5da6cecbabf0a45`.
Reprodukce před opravou: všechny tři politiky zamířily při retry do prvního
kořene. Overwrite skutečně změnil hash předchozího výsledku v soukromé fixture.
Originály zůstaly zachované.

## Přijaté výsledky

`acceptance.log`: locked restore, Release solution bez warnings / errors,
C37 37/37, B119 119/119, service61 61/61, UI47 47/47, C4 21/21, D1 29/29,
D2 engine 18/18, D2 UI 22/22, D2d engine 8/8 a D2d UI 5/5. Celkem **367/367**.
`excel-probe.log` má samostatný skutečný Excel probe **1/1**.

- `before-fix.json` a `before-fix.log`: skutečný červený probe na základní D2,
  0 passed / 3 failed, včetně zničeného prvního výsledku při Overwrite.
- `after-fix.json`: stejný scénář pro všechny politiky po přenosu původní mapy.
  Zachované původní / opravené source SHA, první output SHA, slovníky všech
  předchozích i nových output SHA a skutečné požadované / publikované cesty.
- `retry-ui.json`: skutečné formuláře, filter / selection, odebrání prvního
  řádku a neúspěšný mezikrok CommonDirectory; shodné hash baseline a správný
  `photos (2)` při všech třech politikách.
- `c37.json`, `b119.json`, `c4.json`, `d2-engine.json`, `d2-ui.json` a
  `d1-measurements.json`: aktuální původní sady včetně native cancel / cleanup,
  bounded fronty a zátěže. Nejde o staré publish binárky.
- `excel-probe.json` a `excel-probe.csv`: skutečný Excel 16.0 build 20527,
  private PID, běžné / General otevření vykoná **jen neškodné `=1+1`**,
  Text import ponechá řetězec a HasFormula=false. CSV obsahuje tuto testovací
  aritmetiku, nikoli makra, DDE nebo externí odkazy. SHA-256 před / po je shodné:
  `9126CD65CCA828A2977F8363D6BE55602D58E4A0138FA1BD45E2B9553C73EF06`.
  Vlastní ověřený Excel proces byl ukončen; následný tasklist jeho PID nenalezl.
- `source-sha256.json`: 70 přímých vstupů, normalizace CRLF → LF. Porovnány
  chráněné zdroje, publisher a WindowsFileSafety i nezměněné verze.

CSV politika se nemění; otevřené formula-injection riziko a bezpečný návrh bez
tiché změny hodnot uvádí [CSV / Excel návrh](../../IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL.md).
RootMap neobsahuje prostředky; všechny nové aktuální piny / streamy žijí jen
po dobu aktuální operace. C4d / LGPL / fyzické DPI zůstávají otevřené. Fáze E
nebyla zahájena.

Reprodukce:

```cmd
tests\RadimHub.Tests\run-image-batch-retry.cmd
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --csv-excel-probe
```

Druhý příkaz vyžaduje skutečný místní Excel a ověřuje vlastnictví nové prázdné
instance. Pokud není k dispozici, nesmí se vykázat za skutečný Excel test.
