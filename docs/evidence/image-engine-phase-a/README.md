# Důkazy fáze A — 17. listopadu 2026

- `framework-dependent.json`: 68/68, runtime z instalovaného .NET, běh 07:59:43 UTC.
- `self-contained.json`: 68/68, publikovaný win-x64 EXE, vlastní runtime,
  PATH pouze systém Windows, běh 08:00:16 UTC. Z tohoto běhu je tabulka měření.
- `validation.log`: nezměněný výstup úspěšného `run-phase-a.cmd` (exit 0),
  včetně základních regresí 61/61 a Release buildu s 0 chybami a varováními.
- `nuget-audit.log`: nezměněný výstup skutečného NuGet vulnerability dotazu.
- `probe-source-sha256.json`: SHA-256 zdrojů/config/skriptu a licencí probe;
  u běžných textových zdrojů se před hashováním normalizuje CRLF → LF kvůli
  Git autocrlf. Právní texty v ThirdPartyNotices mají hash původních bajtů
  a vlastní .gitattributes, které je zachovávají beze změny.

JSON a logy jsou kopie skutečně vytvořených souborů, bez ruční úpravy výsledků
nebo časů. Obsahují cesty pouze k již odstraněným syntetickým temp vstupům.
Benchmarky nevytvářely ani neupravovaly osobní fotografie nebo produkční data.
Raw fixtures se reprodukují ze zdrojového writeru a po testu se uklízejí.

UI regrese 47/47 proběhla samostatně v téže Windows relaci; její výsledek je
zaznamenán v [reportu](../../IMAGE_ENGINE_PHASE_A.md). Raw log tohoto UI běhu
nebyl uložen do tohoto archivu.

Reprodukce v novém CMD z kořene repo:

```cmd
tests\RadimHub.ImageEngine.Probe\run-phase-a.cmd
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
```

Nové reporty mají vlastní názvy v TestResults; archivované důkazy se nepřepisují.
