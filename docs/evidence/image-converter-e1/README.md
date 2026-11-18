# E1 — evidence, původ výsledků a reprodukce

[Report E1](../../IMAGE_CONVERTER_PHASE_E1.md) ·
[CSV / licence / návrh E2](../../IMAGE_CONVERTER_E1_DECISIONS.md).

## Nově provedeno v E1

- [Release build](build.log): 0 chyb, 0 varování.
- [Smíšená zátěž — úplný log](soak.log), [úplný JSON a všechny SHA-256](soak.json),
  [měření](measurements.json): 1/1 nový integrační scénář, 8 kol, 148,364 s,
  1 216 dokončených, 6 očekávaných chybných, 394 zrušených položek.
- [Skutečné screenshoty — log](screenshots.log) a [stavy/hashe dávky](capture-evidence.json): 1/1.
- [Symlink diagnostika](symlink-diagnostic.json) a [token oprávnění](privileges.txt):
  CreateSymbolicLinkW s příznaky 0 i 2 vrací 1314. Nejde o úspěšné nové engine testy.
- [Inventura DLL a toolchainu](package-audit.json), [notices ve build výstupu](build-notices.json),
  [shoda všech 42 source pinů se starším manifestem](source-kit-pin-audit.json),
  [NuGet advisory dotaz](nuget-audit.log).
- [Úplný upstream NOTICE](upstream-NOTICE.txt), [index komponent](license-sections.json),
  [pinned workflow](native-workflow.txt), [build script](native-build.cmd.txt),
  [zdroje a SHA stažených podkladů / síťové chyby](upstream-fetch.json).
  Neúspěšné načtení GNU webu není vydáváno za úspěch; licence je obsažena
  v upstream Notice a pinned libheif COPYING odkazuje návrh rozhodnutí.
- [Úplný audit log](audit.log), [rozbor převzatých podkladů](reuse.log),
  [SHA-256 produkčních zdrojů, CRLF → LF](production-source-sha256.json).

## Převzaté výsledky, nikoli nové běhy

Na pokyn uživatele neopakovat hotové testy jsou přebrány důkazy A–D3b.
[Manifest SHA-256](reused-evidence-sha256.json) ukazuje přesné soubory;
[coverage manifest](coverage.json) odděluje nové, převzaté a neověřené body.

Poslední úplná sada: [D3b log 1](../image-converter-d3b/acceptance.log),
[D3b log 2](../image-converter-d3b/remaining-regressions.log),
[souhrn 381/383](../image-converter-d3b/regression-results.json).
Historické úspěšné engine assertion se symlinky jsou v
[D2d C37](../image-converter-d2d/c37.json), nikoli nově získané na tomto hostu.
Celá současná regrese se **neoznačuje za plně zelenou**.

Původní funkční matice/bezpečnostní JSON, SHA originálů a předchozích výsledků:
[B119](../image-converter-d2d/b119.json), [D2 engine](../image-converter-d2d/d2-engine.json),
[D2d engine](../image-converter-d3/d2d-engine.json), [D2d UI](../image-converter-d3/d2d-ui.json),
[D1 zátěž/odezva](../image-converter-d3/d1-measurements.json),
[D3b UI](../image-converter-d3b/d3b-ui.json),
[Excel aritmetický probe](../image-converter-d2d/excel-probe.json).

## Skutečné finální UI

[Dark](basic-dark.png), [Light](basic-light.png),
[pokročilá nastavení Dark](advanced-dark.png), [Light](advanced-light.png),
[běžící konverze](progress.png), [dokončené výsledky](results.png),
[minimum](minimum.png). PrintWindow ze zobrazeného MainForm, žádná montáž.
Logické 100–200% kontroly jsou převzaté z D3b; fyzická DPI, přesuny mezi
monitory, ruční pickery/Explorer a nový vzdálený SMB nejsou nově ověřené.

## Reprodukce pouze doplňků E1 v CMD

```cmd
tests\RadimHub.Tests\run-image-e1.cmd
set PYTHONIOENCODING=utf-8
python tests\e1\audit.py
python tests\e1\reuse.py
python tests\e1\collect.py
```

Python 3 používá pouze standardní knihovnu pro audit/evidenci; aplikace jej
nepotřebuje. `collect.py` kopíruje poslední vlastní E1 report z TestResults,
logy a screenshoty. Audity nepřepínají systémová práva, Developer Mode ani
remote profil. Testovací data vznikají v čerstvém TEMP, ne v uživatelských datech.

Pro dva původní symlink testy až na skutečně oprávněném hostu:

```cmd
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release -- --e1-symlinks
```

Pro plné historické regrese existuje `run-image-redesign.cmd`; v E1 se znovu
nespouštěl. Nativní rebuild ani 42 zdrojových archivů se znovu nevytvářely.
Otevřená CSV a distribuční rozhodnutí zůstávají pro schválení. E2 nezačala.
