# HV-00 · Harvester Migration Kit

Podklady RH-078 pro postupný port FileDownloadu do RadimNexusu. Referenční Python commit `f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`. [Schválená roadmapa Harvesteru](https://github.com/Boomhomer/RadimHub/blob/main/docs/HARVESTER_ROADMAP.md)

| Soubor | Obsah |
| --- | --- |
| AUDIT.md, OUTPUT_CONTRACT.md | Orchestrace, vstupy, výstupy a otevřená rozhodnutí |
| source_catalog.json, catalog_routes.json | Katalog, ruční metadata a Python odkazy na skutečné profily |
| fixtures/, expected/reference.json, TEST_COVERAGE.md | Vzorky, ověřená očekávání a mezery pokrytí |
| ARCHITECTURE_MAPPING.md, MIGRATION_PLAN.md, parity_rules.json | Kandidáti reuse, migrační vlny a evidence sdílených pravidel |
| BENCHMARK.md, benchmark_results.json | Postup a naměřené vzorky |
| REVIEW_FINDINGS.md | Nálezy HV-R01 až HV-R09, rozhodnutí a cílové etapy |
| manifest.json | Přenosné soubory a SHA-256, bez vlastního otisku |

Katalog eviduje 253 zdrojových záznamů, z toho 232 galerijních. Počet zahrnuje explicitní regionální nebo cestní profily a skupiny poskytovatelů. Počet 271 znamená unikátní pojmenované vstupní hostitele po sloučení prefixu `www.` a odstranění portu. Obecné HTTP, dynamické subdomény a wildcard hostitelé jsou z tohoto počtu vynechány. Jde o výpočet nad explicitním rozsahem katalogu. Produkční složka handlers má 60 Python souborů včetně inicializace a sdílených extraktorů. Downloader sestavuje 14 specializovaných služeb, samostatný EPREL downloader tvoří další službu.

## Ověření ve FileDownloadu

Příkazy z kořene repozitáře. Offline reference používá Python, Requests, Pillow a openpyxl. Testovací XLSX je v balíčku připravený pro oba běhové systémy. Lze ho vytvořit ze zdrojového JSON pomocí `python migration/harvester/tools/reference.py --workbook-output workbook-copy.xlsx`. Testovací PNG a ZIP vznikají v dočasném adresáři.

```powershell
python migration/harvester/tools/catalog.py --repo .
python migration/harvester/tools/reference.py --repo .
python -m unittest discover -s migration/harvester/tools -p test_reference_repo.py
python migration/harvester/tools/kit.py validate
```

Referenční případy, kandidátní výsledky, benchmark a katalog s `--repo` ověřují jednotně kořen Git checkoutu, referenční metadata, produkční soubory v HEAD, indexu i pracovním stromu a přítomnost dalších importovatelných souborů. Používají ověřené projektové zdrojové bajty bez cache Pythonu. Katalog přebírá seznamy testů z referenčního commitu. Dokumentační a testovací commity mohou být nad referencí. Generování syntetického XLSX a `kit.py validate` lze spustit i z rozbaleného kitu bez checkoutu FileDownloadu.

V HV-00J prošlo 15/15 přenosných funkčních případů a 13/13 testů ověření reference. Výsledek původní sady 483/484 a hodnoty benchmarku jsou převzaty z HV-00A až HV-00I. Nález HV-R07 vysvětluje zastaralé očekávání Samsung SK. Živý provoz, autentizace a port C# čekají na samostatnou kvalifikaci.

## Aktualizace a přenos

1. Podle MIGRATION_PLAN.md zkontrolujte Git diff nové referenční revize a přejděte na checkout s odpovídajícím produkčním obsahem. Upravte referenci v `tools/reference_repo.py` a vrchní pole `reference_commit` v `source_catalog.json` a `expected/reference.json`. Aktualizujte ruční metadata pro změněné adaptéry a důkazy sdílených pravidel. Důkazům z minulého snapshotu ponechte původní revizi, dokud je znovu neověříte.
2. V příslušném checkoutu sestavte katalog pomocí `python migration/harvester/tools/catalog.py --repo . --write`. Očekávané výsledky nejprve vygenerujte stranou pomocí `python migration/harvester/tools/reference.py --repo . --candidate candidate.json`. Při revizi vyhodnoťte změny chování a potvrďte smysluplná očekávání v expected/reference.json. Ukliďte pomocný kandidát před commitem. Benchmark přeměřte příkazem v BENCHMARK.md.
3. Po review spusťte `python migration/harvester/tools/kit.py refresh` a `validate`. Při přidání přenosného souboru ho přidejte do seznamu FILES v tools/kit.py. Hashuje se přesný obsah včetně konců řádků, které pro Git checkout stabilizuje .gitattributes.
4. Exportujte do nové cesty pomocí `python migration/harvester/tools/kit.py export --output out/Harvester-Migration-Kit.zip`. ZIP obsahuje pouze výslovně evidované soubory a manifest. Po rozbalení lze spustit `python tools/kit.py validate` se standardní knihovnou Pythonu. V RadimHubu lze převzít dokumenty, katalog a testovací data, nástroje Python slouží pro offline referenci proti FileDownloadu. Produkční modul ani jeho distribuce je nepotřebují.
