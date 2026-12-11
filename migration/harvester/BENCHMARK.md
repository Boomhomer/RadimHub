# HV-00G · Výchozí měření Pythonu

Referenční commit `f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`. Windows 11 Pro x64, sestavení 26200, Intel Core i7-10510U (4 jádra, 8 vláken), přibližně 15,8 GiB viditelné RAM. Python 3.14.10, openpyxl 3.1.5, Pillow 13.0.0, Requests 2.34.2.

Spuštění z kořene FileDownload

```powershell
python migration/harvester/tools/benchmark.py --repo . --rows 10000 --delay-ms 5 --repeats 3
```

| Úloha | Parametry | Medián (s) | Špička tracemalloc (MiB) |
| --- | --- | ---: | ---: |
| Načtení XLSX | 10 000 řádků, 4 sloupce | 0,818 | 15,591 |
| Validace URL | 10 000 syntetických URL | 0,060 | 0,001 |
| Deduplikační klíče | 20 000 vstupů, 10 000 unikátních | 0,407 | 1,359 |
| Extrakce Shoptet | 1 000 průchodů, dva snímky na vstup | 0,178 | 0,007 |
| Obrazová konverze | 16 × RGBA 1600 × 1200 do JPEG, opakovaný syntetický PNG | 1,161 | 0,075 |
| Simulovaná dávka, 1 vlákno | 160 položek, 128 unikátních URL | 1,107 | 1,128 |
| Simulovaná dávka, 5 vláken | Stejná práce a umělá latence | 0,334 | 1,388 |

Každá úloha má zahřátí, tři časované průchody a samostatný průchod s tracemalloc. XLSX, HTML a PNG se připravují před měřením. Dávka zahrnuje načtení XLSX, deduplikaci, simulované přenosy s 5 ms na požadavek, zápis, rozkopírování a sestavení výsledků. `--delay-ms 0` zruší umělou latenci. Všechny soubory vznikají v dočasném adresáři, transport je přímo simulovaný a protokolování v konzoli potlačené.

Tracemalloc sleduje přidělení paměti trasovatelné Pythonem během úlohy. Hodnoty nezahrnují například nativní obrazové buffery Pillow, celý RSS, systémovou diskovou cache ani reálný browser proces. Před výkonovou kvalifikací rozšířit měření o izolované RSS/working set, reprezentativní velké soubory, různé galerie a oddělené měření provider latency. Hrubé vzorky jsou v benchmark_results.json.
