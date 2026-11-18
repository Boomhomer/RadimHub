# E1a — testovací a distribuční evidence

[Report](../../IMAGE_CONVERTER_PHASE_E1A.md) ·
[Distribuční rozhodnutí](../../IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md).

## Nové běhy

- [Build](build.log): 0 errors / warnings.
- [CSV safety log](csv-safety.log), [JSON](csv-safety.json): 12/12, včetně
  216 odmítnutí v osmi textových sloupcích; jednotlivé UTF-16 vektory, kontext
  chyb, SHA zachovaných dat a bezezměnového bezpečného CSV.
- [D2 engine log](d2-engine.log), [JSON](d2-engine.json): 18/18, původní
  CSV parser/atomicity/collision/cancel/security assertions beze změny.
- [UI log](batch-ui.log), [JSON](batch-ui.json): 22/22, včetně skutečné chyby
  exportu v Dark i Light, TaskService, accessible text a SHA zachovaných obrázků.
- [Excel log](excel.log), [JSON](excel-probe.json), [soukromá aritmetická fixture](excel-comparison.csv):
  1/1; produkční export odmítnut, testovací CSV pro Excel vytvořeno ručně.
- [Souhrn](regression-results.json): **53/53 nově provedených testů**.
  Nejde o opakování celé 383testové sady; její starší výsledky se nepřepisují.
- [Vývojové selhání nové fixture](development-fixture.json): mylný předpoklad
  NFKC superscript minus → ASCII minus; vysvětlení a oprava očekávání v reportu.
- [Přesný produkční patch](production.patch), [hranice zdrojů a SHA](source-boundaries.json),
  [aktuální symlink status](symlink-status.json).

## Konkrétní native podklady

- [PE včetně delay importů a ABI baseline](native-pe.json): skutečná DLL,
  702 jmen/ordinalů; nezávislý rebuild se neprovedl.
- [Tři přesné source archivy](source-archives.json): nově stažené a porovnané
  s historickými délkami a SHA ze 42archivového manifestu. Samotné ZIPy jsou
  v `TestResults/image-converter-e1a/native-source`, ne distribuční release.
- [Linkovací source důkazy s řádky](link-source-evidence.json), [audit log](native-audit.log).
- [Přesné granty, commity, URL, SHA a řádky](license-grants.json),
  [úplné knihovní licence/hlavičky](license-sources.zip), [log](license-audit.log).
- [Toolchain audit](toolchain.json): není provedený rebuild/relink ani změna
  backendu. Licenční připravenost z těchto podkladů samotných neplyne.

## Reprodukce v CMD

```cmd
tests\RadimHub.Tests\run-image-csv-safety.cmd
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --csv-excel-probe
set PYTHONIOENCODING=utf-8
python tests\e1a\native_audit.py
python tests\e1a\license_audit.py
python tests\e1a\collect.py
python tests\e1a\verify_evidence.py
```

Excel příkaz je volitelný a vyžaduje soukromou novou instanci; žádná uživatelská
data se neotvírají. Python používá jen standardní knihovnu pro audit, nikoli
runtime aplikace. Stahované zdrojové soubory se nespouštějí. Symlink diagnostika
nemění systémová oprávnění/registry/Developer Mode. Je-li fixture nově dostupná,
collector odmítne uzavřít report bez spuštění původních engine scénářů.

Čtyři formáty, schválené UI, verzování a remote profil zůstaly beze změny.
E2 a veřejné vydání nejsou tímto schválené.
