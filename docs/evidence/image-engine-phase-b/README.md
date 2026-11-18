# Důkazy fáze B — 17. listopadu 2026

Archiv skutečných výsledků finálního běhu:

- `framework-dependent.json`: 119 prošlo, 0 selhalo; instalovaný .NET runtime.
- `native-replacement-run.json`: 119/119 v self-contained privátní kopii se
  změněným hashem nativní DLL, PATH pouze systém Windows.
- `self-contained.json`: 119/119 v původním self-contained publish,
  PATH pouze systém Windows.
- `replacement-proof.json`: skutečné původní/upravené SHA-256, úspěšný child
  běh; native rebuild výslovně nebyl proveden. Proof časově odpovídá právě
  archivovanému replacement běhu.
- `validation.log`: nezměněný výstup úspěšného `run-phase-b.cmd`, včetně Release
  buildu, základních regresí 61/61, publish a REPLACEMENT PASS.
- `ui-regressions.log`: samostatný skutečný finální UI běh 47/47.
- `nuget-audit.log`: úspěšný dotaz s transitivními balíčky, bez známých
  zranitelných balíčků podle použitých NuGet zdrojů.
- `shell-publish.log`: skutečný win-x64 publish nezměněného Shell projektu;
  přeneslo se všech pět ThirdPartyNotices/inventory souborů z knihovny.
- `source-kit.log`, `source-kit-verified.log`, `source-kit-bundle-complete.json`:
  skutečný download a následná kontrola 42 immutable source archivů,
  celkem 315 069 773 B ZIP dat, se SHA-256. Velké ZIPy zůstávají lokálně v
  `TestResults/image-processing/source-kit`, mimo Git. Inventura a hashes jsou
  plně reviewovatelné zde a v produkčních ThirdPartyNotices.
- `source-sha256.json`: otisky zdrojů, konfigurace, testů, linked fixture
  a potřebných společných build vstupů. Běžné texty normalizují CRLF → LF;
  upstream právní TXT jsou hashovány beze změny původních bajtů.

JSON/logy ani časy nebyly ručně upravovány. Cesty v chybových scénářích se
týkají pouze již odstraněných syntetických TEMP fixtures. Žádné osobní obrázky,
links.json nebo nastavení aplikace nebyly použity jako testovací data.

Reprodukce: [testovací návod](../../../tests/RadimHub.ImageProcessing.Tests/README.md),
[report B](../../IMAGE_ENGINE_PHASE_B.md),
[zdrojový doprovod / LGPL](../../IMAGE_PROCESSING_DISTRIBUTION.md).
