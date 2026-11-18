# Evidence E1b

- `host.json`, `toolchain.json`: místní instalace a použité nástroje.
- `source-archives.json`, `release-pins.json`, `source-checkouts.log`,
  `extra-sources.json`, `inputs.json`: kontrola proti manifestu fáze B,
  původ Windows projektů a doplňkové vstupy. Suffix .LIB zahrnuje také
  textové COPYING.LIB; tabulka generovaných projektů rozlišuje vstup kompilátoru.
- `vendor-shell.json`, `baseline-shell.json`, `modified-shell.json`:
  cesta a hash modulu načteného v izolovaném publikovaném Shellu, rozměry
  dekódovaného AVIF a přítomnost značky z upraveného libheif.
- `baseline-abi.json`, `modified-abi.json`: AMD64, exporty a ordinaly,
  importy, původ deklarací a skutečné nativní údaje o konfiguraci.
- `kit-replay.json`, `native-lineage.json`: integrita doručeného kitu,
  vstupy pro relink, upravený zdroj, objekt, knihovna a výsledná DLL.
- `symlinks.json`: oba původní scénáře provedené na tomto hostu před relinkem.
- `suites.json`: výsledky původních B/C/D sad s upravenou DLL.
- `logs.zip`: úplné MSBuild logy, linker mapa, výpisy dumpbin, odpovídající
  deklarace a logy i strojové výsledky kvalifikace. Při volání GUI Configure
  zůstal přesměrovaný stdout prázdný; vygenerované projekty a jejich kompilaci
  dokládá static.log. Jednotlivé testovací procesy zaznamenávají načtené moduly.
- `artifact-hashes.json`: SHA-256 souborů evidence kromě manifestu samotného.

Velký source/relink ZIP je uložen mimo Git. Pokyny pro obnovu vstupů, sestavení
a kontrolu jsou v [reportu E1b](../../IMAGE_CONVERTER_PHASE_E1B.md).
