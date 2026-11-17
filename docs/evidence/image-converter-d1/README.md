# Přijatá evidence D1

Základ `1c1111d47db92519257891c3eca05f14e74ca347`, Windows x64 / .NET 10,
stejná větev `feature/image-converter-0.2.0`. C4d zůstává otevřená.
Kontext a omezení: [report D1](../../IMAGE_CONVERTER_PHASE_D1.md).

- `acceptance.log`: locked restore, Release build bez warnings / errors,
  C37 37/37, B119 119/119, service61 61/61, UI47 47/47, C4 21/21 a D1 29/29.
- `measurements.json`: skutečný 24Mpx náhled, import 5 000 souborů, UI heartbeat,
  počet kontrol a konečná kontrola GDI / process handles při 40 náhledech.
- `batch-regression.json`, `image-regression.json`, `c4-regression.json`:
  strukturovaná evidence dosavadních skutečně spuštěných sad, nikoli staré
  self-contained binárky z předchozí fáze.
- `workspace-dark.png`, `workspace-light.png`: PrintWindow živého formuláře,
  100 % DPI. Pouze syntetické fixture; nejde o osobní fotografie ani mockup.
- `source-sha256.json`: 50 přímých vstupů etapy a testů, SHA-256 po normalizaci
  CRLF na LF. Chráněné zdroje Shell / Rozcestník / Core / Contracts / shared
  artwork jsou navíc porovnány proti výchozímu commitu a beze změny.

Testy logického škálování nenahrazují fyzický přesun mezi různými DPI monitory.
Skutečný SMB loopback není vzdálená kvalifikace; C4 JSON uvádí konkrétní probe
a odmítnutí, pokud neprokázal no-replace schopnost. LGPL gate zůstává otevřená.

Reprodukce:

```cmd
tests\RadimHub.Tests\run-image-workspace.cmd
```
